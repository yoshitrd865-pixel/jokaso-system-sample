using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.EntityFrameworkCore;
using SampleJokaso.Infrastructure.Data;
using SampleJokaso.Infrastructure.Services;
using System;
using System.Security.Claims;
using SampleJokaso.Api;
using SampleJokaso.Api.Auth;
using SampleJokaso.Core.Entities;
using SampleJokaso.Core.Security;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Mvc.Authorization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

var builder = WebApplication.CreateBuilder(args);

// DbContext と サービスの登録
// 接続先は ConnectionStrings:Default（環境変数 ConnectionStrings__Default）で変更可能。E2E テストで DB のコピーを使う用途
builder.Services.AddDbContext<JokasoDbContext>(options =>
    options.UseSqlite(builder.Configuration.GetConnectionString("Default") ?? "Data Source=sample.db"));

builder.Services.AddScoped<InspectionReportPdfService>();
builder.Services.AddScoped<JokasoAssignmentService>();
builder.Services.AddScoped<JokasoCustomerService>();
builder.Services.AddScoped<ExcelImportService>();
// ブロワー案件の写真（保存場所と、写真帳の作成）
builder.Services.AddSingleton<SampleJokaso.Api.Services.BlowerPhotoStore>();
builder.Services.AddSingleton<SampleJokaso.Api.Services.RequestPhotoStore>();
builder.Services.AddScoped<SampleJokaso.Api.Services.BlowerPhotoBookService>();
// バックアップ（毎日の自動バックアップ、状況の画面、年度まるごとダウンロード）
builder.Services.AddSingleton<SampleJokaso.Api.Services.BackupService>();
builder.Services.AddSingleton<SampleJokaso.Api.Services.OffsiteBackupService>();
// サンプル版：毎日の自動バックアップ・社外への保存は、動かさない
builder.Services.AddScoped<SampleJokaso.Api.Services.BackupBundleService>();
builder.Services.AddScoped<SampleJokaso.Api.Services.ModelMasterExcelService>();   // 型式マスターのExcel書き出し・取り込み（管理者）
// MAUI オフライン端末との背景自動同期 API（SyncController）用。Web側（InspectionController）は変更せず既存動作を維持する。
builder.Services.AddScoped<InspectionUpsertService>();
builder.Services.AddScoped<SampleJokaso.Api.Services.InspectionSaveService>();   // 点検の保存の入口（Web・アプリ共通の決まり）

// ===== ログイン（認証） =====
// Web版：Cookie でログイン。アプリ（MAUI）：ログインAPIで受け取ったトークン（Authorization: Bearer）で通信する。
// アカウントはサーバーのDB（AppUsers）で一元管理し、管理者が Web 版の「担当者アカウント」画面で追加・停止・削除する。
var dataDir = TokenService.DataDirectory(builder.Configuration);
Directory.CreateDirectory(dataDir);
builder.Services.AddDataProtection().PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDir, "keys")));
builder.Services.AddSingleton<TokenService>();
builder.Services.AddSingleton<SampleJokaso.Api.Services.LoginThrottle>();   // ログインの総当たり対策（失敗が続いたら、ロック）
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    // Render のリバースプロキシ経由（https）でも、Cookie などが正しく動くようにする
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    o.KnownNetworks.Clear();
    o.KnownProxies.Clear();
});
builder.Services.AddAuthentication("Smart")
    .AddPolicyScheme("Smart", "Smart", o =>
    {
        o.ForwardDefaultSelector = ctx =>
            ctx.Request.Headers.Authorization.ToString().StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase)
            || ctx.Request.Path.StartsWithSegments("/api")
            // アプリ（MAUI）のSignalR接続は、WebSocketの都合で、トークンをクエリ（access_token）で渡す
            || (ctx.Request.Path.StartsWithSegments("/hubs") && ctx.Request.Query.ContainsKey("access_token"))
                ? TokenAuthenticationHandler.SchemeName
                : CookieAuthenticationDefaults.AuthenticationScheme;
    })
    .AddCookie(CookieAuthenticationDefaults.AuthenticationScheme, o =>
    {
        o.LoginPath = "/Account/Login";
        o.AccessDeniedPath = "/Account/Login";
        o.ExpireTimeSpan = TimeSpan.FromDays(30);
        o.SlidingExpiration = true;
        o.Cookie.Name = "sample_auth";
        o.Cookie.HttpOnly = true;
        o.Cookie.SameSite = SameSiteMode.Lax;
        o.Cookie.SecurePolicy = builder.Environment.IsDevelopment() ? CookieSecurePolicy.SameAsRequest : CookieSecurePolicy.Always;   // 本番（https）では、https のときだけ送る
        // アカウントが停止・削除されたら、ログイン中のブラウザも次の操作でログアウトさせる
        o.Events.OnValidatePrincipal = async ctx =>
        {
            var idText = ctx.Principal?.FindFirstValue(ClaimTypes.NameIdentifier);
            var db = ctx.HttpContext.RequestServices.GetRequiredService<JokasoDbContext>();
            // 権限（役割）が変わっていたら、ログインし直してもらう（降ろされた人が、古い権限のまま使い続けないように）
            var roleText = ctx.Principal?.FindFirstValue(ClaimTypes.Role);
            var tf = ctx.HttpContext.RequestServices.GetRequiredService<SampleJokaso.Api.Services.TwoFactorPolicy>();
            var cur = int.TryParse(idText, out var id) ? await db.AppUsers.AsNoTracking().Where(u => u.Id == id && u.IsActive && (roleText == null || u.Role.ToString() == roleText))
                .Select(u => new { u.Role, u.TotpEnabled }).FirstOrDefaultAsync() : null;
            // 2段階認証が必要な役割で、まだ登録していない人は、ログインし直し（→ 登録の画面）
            var ok = cur != null && !(tf.AppliesToRole(cur.Role) && !cur.TotpEnabled);
            // パソコンで、30分（＋余裕）使っていなければ、ログインを無効にする（ログアウトし忘れ対策。スマホ・タブレットは対象外）
            if (ok && SampleJokaso.Api.Services.IdleLogout.IsExpired(ctx.HttpContext, DateTimeOffset.UtcNow)) ok = false;
            if (!ok)
            {
                ctx.RejectPrincipal();
                await ctx.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
            }
        };
        // 権限のない画面を開いたとき：ログイン画面へ送ると、ログイン済みの人は、元の画面へ戻され、行き来が止まらない（ブラウザに「リダイレクトが多すぎます」）。
        // その場で、403と、短い知らせを返す
        o.Events.OnRedirectToAccessDenied = async ctx =>
        {
            ctx.Response.StatusCode = StatusCodes.Status403Forbidden;
            ctx.Response.ContentType = "text/html; charset=utf-8";
            await ctx.Response.WriteAsync("<!DOCTYPE html><html lang=\"ja\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>この画面は使えません</title></head>"
                + "<body style=\"font-family:sans-serif;padding:24px;\"><p>この画面は、いまのアカウントでは使えません。</p><p><a href=\"/\">← トップへ戻る</a></p></body></html>");
        };
    })
    .AddScheme<AuthenticationSchemeOptions, TokenAuthenticationHandler>(TokenAuthenticationHandler.SchemeName, _ => { });
builder.Services.AddAuthorization();
// 2段階認証。環境変数 TwoFactor__Required（true／false）で、ON/OFF。決めなければ OFF（アプリを配ってから、true にする）。
// 対象の役割は、TwoFactor__Roles（既定：Administrator,Office,FieldWorker,Viewer＝全員）
builder.Services.AddSingleton(new SampleJokaso.Api.Services.TwoFactorPolicy(
    builder.Configuration.GetValue<bool?>("TwoFactor:Required") ?? false,
    SampleJokaso.Api.Services.TwoFactorPolicy.ParseRoles(builder.Configuration["TwoFactor:Roles"])));
// フォームの偽造防止用の Cookie に、https で来たときは「https のときだけ送る」印を付ける
// （Always にすると、http で来たときにエラーになるため。本番は、Render が必ず https で受ける）
builder.Services.AddAntiforgery(o => o.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest);
// ブラウザに「このサイトは、必ず https で開く」と覚えさせる期間（既定の30日 → 1年）
builder.Services.AddHsts(o => o.MaxAge = TimeSpan.FromDays(365));
builder.Services.AddSignalR();

// すべての画面・APIを、ログインしている人だけに限定する（ログイン画面とログインAPIだけが例外）
builder.Services.AddControllersWithViews(o => o.Filters.Add(new AuthorizeFilter()));

var app = builder.Build();

app.UseForwardedHeaders();

// セキュリティ用の応答ヘッダー（画面の埋め込みの禁止・種類の決めつけの禁止・読み込み元の限定）。個人情報を含む画面は、端末に残さない（no-store）
app.Use(async (ctx, next) =>
{
    var h = ctx.Response.Headers;
    h["X-Content-Type-Options"] = "nosniff";
    h["X-Frame-Options"] = "SAMEORIGIN";
    h["Referrer-Policy"] = "strict-origin-when-cross-origin";
    h["Permissions-Policy"] = "camera=(self), microphone=(), geolocation=(self)";   // 位置は、元請けの依頼の地図（「いまの場所」）で使う
    ctx.Response.OnStarting(() =>
    {
        var type = ctx.Response.ContentType ?? "";
        if (type.StartsWith("text/html", StringComparison.OrdinalIgnoreCase))
        {
            // 画面（HTML）だけに、読み込み元の制限をかける（PDF・Excel・ZIPには、かけない。ブラウザのPDF表示が、止まることがあるため）。
            // 読み込み元は、自分自身と、使っている2つのCDN（Bootstrap・SignalR・地図の部品）だけ。地図の絵（画像）は、国土地理院から。画面の中の、書きこみのスクリプトがあるため 'unsafe-inline' は許す
            ctx.Response.Headers["Content-Security-Policy"] = "default-src 'self'; " +
                "script-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net https://cdnjs.cloudflare.com; " +
                "style-src 'self' 'unsafe-inline' https://cdn.jsdelivr.net; " +
                "img-src 'self' data: blob: https://cyberjapandata.gsi.go.jp; font-src 'self' data: https://cdn.jsdelivr.net; " +
                "connect-src 'self' ws: wss:; frame-ancestors 'self'; base-uri 'self'; form-action 'self'; object-src 'none'";
            ctx.Response.Headers["Cache-Control"] = "no-store";   // 個人情報を含む画面は、端末に残さない
        }
        return Task.CompletedTask;
    });
    await next();
});

// 起動時にデータベースの自動作成・マイグレーションを適用
using (var scope = app.Services.CreateScope())
{
    var services = scope.ServiceProvider;
    try
    {
        var dbContext = services.GetRequiredService<JokasoDbContext>();

        // 未適用のマイグレーションがある場合は、適用前の DB ファイルを退避する
        // （テーブル再作成を伴うマイグレーションはトランザクション外で実行されるため、途中失敗時に復元できるようにする）
        var dbFile = dbContext.Database.GetDbConnection().DataSource;
        if (File.Exists(dbFile) && dbContext.Database.GetPendingMigrations().Any())
        {
            File.Copy(dbFile, $"{dbFile}.bak_{DateTime.Now:yyyyMMddHHmmss}_before_migrate", overwrite: false);
        }

        dbContext.Database.Migrate();

        // 緊急用：スマホと回復コードを、両方なくして、入れなくなった人の、2段階認証を解除する（次のログインで、登録し直し）。
        // 環境変数 RESET_TWOFACTOR_USERNAME に、そのIDを入れて、再起動。**終わったら、この環境変数を消す**（残すと、起動のたびに解除される）
        var resetTf = Environment.GetEnvironmentVariable("RESET_TWOFACTOR_USERNAME");
        if (!string.IsNullOrWhiteSpace(resetTf))
        {
            var target = dbContext.AppUsers.FirstOrDefault(u => u.Username == resetTf.Trim());
            if (target != null && target.TotpEnabled)
            {
                target.TotpEnabled = false; target.TotpSecret = null; target.TotpStamp = null; target.RecoveryHashes = null; target.TotpLastStep = 0;
                SampleJokaso.Infrastructure.Services.AuditHelper.Add(dbContext, "システム", "2段階認証の解除", $"ID {target.Username}", "サーバーの設定（RESET_TWOFACTOR_USERNAME）による");
                dbContext.SaveChanges();
            }
        }

        // サンプル版：作り物のお客様・点検の記録・アカウントを入れる（空のときだけ）
        SampleJokaso.Api.Services.SampleSeeder.SeedAsync(services, services.GetRequiredService<ILogger<Program>>()).GetAwaiter().GetResult();

        // 環境変数 INITIAL_ADMIN_PASSWORD があれば、アカウントが0件のときに最初の管理者を自動作成する
        // （未設定なら、初回アクセス時の「初回設定」画面で作成する）
        var initialPassword = Environment.GetEnvironmentVariable("INITIAL_ADMIN_PASSWORD");
        if (!string.IsNullOrWhiteSpace(initialPassword) && !dbContext.AppUsers.Any())
        {
            var initialUser = Environment.GetEnvironmentVariable("INITIAL_ADMIN_USERNAME");
            dbContext.AppUsers.Add(new AppUser
            {
                Username = string.IsNullOrWhiteSpace(initialUser) ? "admin" : initialUser.Trim(),
                DisplayName = "管理者",
                PasswordHash = PasswordHasher.Hash(initialPassword),
                Role = AppUserRole.Administrator,
            });
            dbContext.SaveChanges();
        }
    }
    catch (Exception ex)
    {
        var logger = services.GetRequiredService<ILogger<Program>>();
        logger.LogError(ex, "データベースの自動適用中にエラーが発生しました。");
    }
}

if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    app.UseHsts();
}

// .apk は既定の FileExtensionContentTypeProvider に含まれず、既定では ServeUnknownFileTypes=false のため
// 物理ファイルが存在してもStaticFileMiddlewareが配信をスキップし404になる。MIMEタイプを明示登録して配信可能にする。
var contentTypeProvider = new FileExtensionContentTypeProvider();
contentTypeProvider.Mappings[".apk"] = "application/vnd.android.package-archive";
app.UseStaticFiles(new StaticFileOptions
{
    ContentTypeProvider = contentTypeProvider,
});
app.UseRouting();

// サンプル版：壊れる操作・ファイルの受け付けは、だれにも使わせない
app.Use(async (ctx, next) =>
{
    var why = await SampleJokaso.Api.Services.SampleGuard.RejectAsync(ctx.Request);
    if (why != null)
    {
        ctx.Response.StatusCode = 403;
        ctx.Response.ContentType = "text/html; charset=utf-8";
        await ctx.Response.WriteAsync("<!DOCTYPE html><html lang=\"ja\"><head><meta charset=\"utf-8\"><meta name=\"viewport\" content=\"width=device-width, initial-scale=1\"><title>サンプル版</title></head>"
            + "<body style=\"font-family:sans-serif;padding:24px;\"><p>" + why + "</p><p><a href=\"/\">← トップへ戻る</a></p></body></html>");
        return;
    }
    await next();
});
app.UseAuthentication();
app.UseAuthorization();

// 元請け（Viewer）は、見るだけ：管理簿の閲覧と、PDF・一覧のダウンロード、依頼を出すこと以外は、すべて断る
app.Use(async (ctx, next) =>
{
    if (ctx.User.IsInRole("Viewer"))
    {
        var p = ctx.Request.Path;
        bool read = HttpMethods.IsGet(ctx.Request.Method) || HttpMethods.IsHead(ctx.Request.Method);
        bool ok = p.StartsWithSegments("/hubs") || p.StartsWithSegments("/Account") || p.StartsWithSegments("/Session")
            || p.StartsWithSegments("/Request")   // 元請けからの依頼（出す・見る・取り下げ）。会社だけの操作は、RequestController で断る
            || (read && (p == "/" || p.Equals("/Ledger", StringComparison.OrdinalIgnoreCase)
                || p.Equals("/Ledger/Index", StringComparison.OrdinalIgnoreCase)
                || p.Equals("/Ledger/Summary", StringComparison.OrdinalIgnoreCase)
                || p.Equals("/Ledger/MonthBundle", StringComparison.OrdinalIgnoreCase)
                || p.Equals("/Ledger/ExportList", StringComparison.OrdinalIgnoreCase)
                || p.Equals("/Ledger/DownloadZip", StringComparison.OrdinalIgnoreCase)
                || p.Equals("/Report/DownloadPdf", StringComparison.OrdinalIgnoreCase)
                || p.StartsWithSegments("/Home")
                || p.Equals("/Blower/Export", StringComparison.OrdinalIgnoreCase)
                || p.Equals("/Blower/PhotoBook", StringComparison.OrdinalIgnoreCase)));
        if (!ok)
        {
            ctx.Response.StatusCode = 403;
            await ctx.Response.WriteAsync("この操作はできません。（元請けのアカウントは、閲覧とダウンロードだけです）");
            return;
        }
    }
    await next();
});

// データを変更するリクエスト（点検の保存・担当の変更など）が成功したら、接続中の全端末に「更新あり」を知らせる。
// 受け取った側（Web画面・アプリ）が、各自で最新を取り直す。通知にデータは載せない。
app.Use(async (ctx, next) =>
{
    await next();
    var path = ctx.Request.Path;
    if (!HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method) && !HttpMethods.IsOptions(ctx.Request.Method)
        && ctx.Response.StatusCode < 400
        && ctx.User.Identity?.IsAuthenticated == true
        && !path.StartsWithSegments("/hubs") && !path.StartsWithSegments("/Account") && !path.StartsWithSegments("/Session") && !path.StartsWithSegments("/api/auth"))
    {
        try { await ctx.RequestServices.GetRequiredService<IHubContext<SyncHub>>().Clients.All.SendAsync("changed"); }
        catch (Exception ex) { ctx.RequestServices.GetRequiredService<ILogger<Program>>().LogWarning(ex, "更新通知の送信に失敗しました。"); }
    }
});

app.MapHub<SyncHub>("/hubs/sync").RequireAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Ledger}/{action=Index}/{id?}");

app.Run();