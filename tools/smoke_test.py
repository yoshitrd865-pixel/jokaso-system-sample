# サンプル版の動作確認（手元のサーバー用）。使い方：
#   python tools/smoke_test.py http://localhost:5177 sensei パスワード
# 台帳を見る → 点検を入力する → 帳票（PDF）を見る が動くこと、壊れる操作が断られることを確かめる。
import html, re, sys, json, urllib.request, urllib.parse, urllib.error, http.cookiejar

B, USER, PW = sys.argv[1].rstrip('/'), sys.argv[2], sys.argv[3]
ok_all = True


def check(name, cond):
    global ok_all
    ok_all &= bool(cond)
    print(('OK ' if cond else 'NG ') + name)


op = urllib.request.build_opener(urllib.request.HTTPCookieProcessor(http.cookiejar.CookieJar()))


def get(p):
    try:
        r = op.open(B + p, timeout=60)
        b = r.read(); ct = r.headers.get('Content-Type', '')
        return r.status, (html.unescape(b.decode('utf-8', 'ignore')).encode() if 'html' in ct else b), ct
    except urllib.error.HTTPError as e:
        return e.code, e.read(), ''


def post(p, data, ctype='application/x-www-form-urlencoded'):
    body = urllib.parse.urlencode(data, doseq=True).encode() if isinstance(data, (dict, list)) else data
    try:
        r = op.open(urllib.request.Request(B + p, body, {'Content-Type': ctype}), timeout=60)
        return r.status, r.read()
    except urllib.error.HTTPError as e:
        return e.code, e.read()


st, h, _ = get('/Account/Login')
h = h.decode()
check('ログイン画面に「サンプル」の注意が出る', 'これはサンプルです' in h)
tok = re.search(r'name="__RequestVerificationToken"[^>]*value="([^"]*)"', h).group(1)
post('/Account/Login', {'username': USER, 'password': PW, '__RequestVerificationToken': tok})
st, h, _ = get('/')
h = h.decode()
check('ログインして、台帳が見える', st == 200 and '管理簿' in h)
check('台帳の画面にも、注意が出る', 'これはサンプルです' in h)
nos = re.findall(r'data-id="(\d+)"', h)
check('お客様（作り物）が出る', len(set(nos)) >= 10 or '番地' in h)

# 点検を入力する（12月度。初期値のまま保存）
jid = 4
st, f, _ = get(f'/Inspection/GetModalForm/{jid}?month=12&year=2026')
f = f.decode()
check('点検の入力画面が開く', st == 200 and 'SaveModal' in f or 'InspectionDate' in f)
data = []
for m in re.finditer(r'<input([^>]*)>', f):
    a = m.group(1)
    g = lambda k: (re.search(k + r'="([^"]*)"', a) or [None, None])[1]
    nm, t, v = g('name'), g('type'), g('value')
    if not nm: continue
    if t in ('radio', 'checkbox') and 'checked' not in a: continue
    data.append((nm, v or ''))
for m in re.finditer(r'<textarea[^>]*name="([^"]*)"[^>]*>(.*?)</textarea>', f, re.S):
    data.append((m.group(1), m.group(2)))
for m in re.finditer(r'<select[^>]*name="([^"]*)"[^>]*>(.*?)</select>', f, re.S):
    sel = re.search(r'<option[^>]*selected[^>]*value="([^"]*)"|<option[^>]*value="([^"]*)"[^>]*selected', m.group(2)) or re.search(r'<option[^>]*value="([^"]*)"', m.group(2))
    if sel: data.append((m.group(1), next(x for x in sel.groups() if x is not None)))
data = [(k, v) for k, v in data if k != 'InspectionDate'] + [('InspectionDate', '2026-11-27')]


def multipart(fields, files=()):
    bd = 'smokeboundary'
    nl = '\r\n'
    out = b''
    for k, v in fields:
        out += (f'--{bd}{nl}Content-Disposition: form-data; name="{k}"{nl}{nl}{v}{nl}').encode()
    for k, fn, content in files:
        out += (f'--{bd}{nl}Content-Disposition: form-data; name="{k}"; filename="{fn}"{nl}'
                f'Content-Type: application/octet-stream{nl}{nl}').encode() + content + nl.encode()
    return out + f'--{bd}--{nl}'.encode(), f'multipart/form-data; boundary={bd}'


# 画面と同じ送り方（FormData = multipart）で保存する
st, b = post('/Inspection/SaveModal', *multipart(data))
check(f'点検を保存できる（画面と同じ送り方。{st}）', st == 200)
st, b = post('/Inspection/SaveModal', *multipart(data, [('Photos', 'a.jpg', b'x' * 10)]))
check('写真つきの保存は、断られる', st == 403)

# 帳票を見る
st, pdf, ct = get(f'/Report/DownloadPdf?jokasoId={jid}&year=2026&month=12')
check('帳票（PDF）が開ける', st == 200 and pdf[:4] == b'%PDF')
st, pdf, ct = get(f'/Report/DownloadPdf?jokasoId={jid}&year=2026&month=6')
check('6月度の帳票（作り物の記録）も開ける', st == 200 and pdf[:4] == b'%PDF')
try:
    import pymupdf
    txt = ''.join(pg.get_text() for pg in pymupdf.open(stream=pdf, filetype='pdf')).replace(' ', '')
    check('帳票の会社名は、作り物（サンプル環境）', 'サンプル環境' in txt)
except ImportError:
    print('（pymupdf がないので、帳票の文字の確認は省略）')

# 壊れる操作は、断られる
for p in ['/Backup', '/Users', '/Cleanup', '/Apk', '/ModelTransfer', '/Ledger/Import/Template', '/Ledger/DownloadZip?month=6',
          '/Inspection/DeleteRecord?jokasoId=4&month=12', '/Account/ChangePassword', '/api/auth/login']:
    check(f'使えない：{p}', get(p)[0] == 403)
st, _ = post('/Inspection/Delete', {'jokasoId': 4, 'year': 2026, 'month': 12})
check('使えない：点検の削除', st == 403)
st, _ = post('/JokasoModel/Delete/1', {})
check('使えない：型式の削除', st == 403)
st, _ = post('/Blower/Photos/Add', b'--x\r\nContent-Disposition: form-data; name="a"\r\n\r\n1\r\n--x--\r\n', 'multipart/form-data; boundary=x')
check('使えない：写真の受け付け', st == 403)
st, _ = post('/Request/Create', b'--x\r\nContent-Disposition: form-data; name="kind"\r\n\r\nNew\r\n--x--\r\n', 'multipart/form-data; boundary=x')
check('使えない：依頼の写真つき送信', st == 403)
st, _ = post('/Users/Create', {'username': 'x', 'password': 'y'})
check('使えない：アカウントの追加', st == 403)
st, h, _ = get('/Request')
check('依頼の画面（作り物の1件）', st == 200 and '見本 太郎' in h.decode())
print('ALL OK' if ok_all else 'SOME NG')
