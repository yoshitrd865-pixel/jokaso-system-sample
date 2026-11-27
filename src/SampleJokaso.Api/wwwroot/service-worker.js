// v4: 事前キャッシュ対象を実在するファイルのみに修正（旧バージョンは存在しない
// /lib/bootstrap/... 等を含んでいたため cache.addAll が必ず失敗し、何もキャッシュされていなかった）。
// あわせて、現場が完全オフライン（電波ゼロ）でも測定器カメラOCRが動作するよう、
// Tesseract.js 本体・WASMコア・言語データ（eng.traineddata）を事前キャッシュする。
const CACHE_NAME = 'jokaso-pwa-v8';   // v8：アイコンを、新しいロゴに変えた
// ログインが必要になったため、トップ画面（'/'）は事前キャッシュしない（ログイン画面を保存してしまうため）
const ASSETS_TO_CACHE = [
  '/manifest.json',
  '/images/icon-192.png',
  '/images/icon-512.png',
  '/lib/insp-input-extras.js',
  '/lib/pdfjs/pdf.min.js',
  '/lib/pdfjs/pdf.worker.min.js',
  '/lib/tesseract/tesseract.min.js',
  '/lib/tesseract/worker.min.js',
  '/lib/tesseract/tesseract-core-lstm.js',
  '/lib/tesseract/tesseract-core-lstm.wasm',
  '/lib/tesseract/tessdata/eng.traineddata.gz',
];

// 変化しない静的アセットのみキャッシュ対象とする（サーバーが動的に描画するページや
// 点検モーダルのHTML断片等は対象外。これらまで一度キャッシュしてしまうと、
// 保存直後の再読込で更新前の内容が返ってしまう不具合になるため）
const STATIC_PATH_PREFIXES = ['/lib/', '/images/'];
const STATIC_EXACT_PATHS = ['/manifest.json'];
function isStaticAsset(pathname) {
  return STATIC_EXACT_PATHS.includes(pathname) || STATIC_PATH_PREFIXES.some((p) => pathname.startsWith(p));
}

self.addEventListener('install', (event) => {
  event.waitUntil(
    caches.open(CACHE_NAME).then((cache) => cache.addAll(ASSETS_TO_CACHE))
  );
  self.skipWaiting();
});

// 旧バージョンのキャッシュを破棄
self.addEventListener('activate', (event) => {
  event.waitUntil(
    caches.keys()
      .then((keys) => Promise.all(keys.filter((k) => k !== CACHE_NAME).map((k) => caches.delete(k))))
      .then(() => self.clients.claim())
  );
});

self.addEventListener('fetch', (event) => {
  if (event.request.method !== 'GET') return;

  const url = new URL(event.request.url);
  if (url.origin !== self.location.origin) return;

  if (isStaticAsset(url.pathname)) {
    // 静的アセット（OCRライブラリ・アイコン等）：キャッシュ優先。
    // 初回オンライン時に取得できた分はオフライン利用に備えて追記保存する
    event.respondWith(
      caches.match(event.request).then((cached) => {
        if (cached) return cached;
        return fetch(event.request).then((response) => {
          if (response.ok) {
            const clone = response.clone();
            caches.open(CACHE_NAME).then((cache) => cache.put(event.request, clone));
          }
          return response;
        });
      })
    );
    return;
  }

  // ページ本体・点検モーダル等の動的コンテンツ：ネットワーク優先で常に最新を取得し、
  // 完全にオフラインで接続できないときだけ事前キャッシュ済みのアプリシェル（'/'）へ
  // フォールバックする（キャッシュには書き戻さない＝保存直後の内容とズレない）
  event.respondWith(
    fetch(event.request).catch(() => caches.match('/'))
  );
});
