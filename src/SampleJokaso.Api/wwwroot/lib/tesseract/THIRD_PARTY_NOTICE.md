# Tesseract.js（同梱ライブラリについて）

このディレクトリには、測定器カメラOCR自動入力機能（電波ゼロの現場でも動作するローカルOCR）のために
[Tesseract.js](https://github.com/naptha/tesseract.js) と [tesseract.js-core](https://github.com/naptha/tesseract.js) を
そのまま同梱しています。外部APIには一切送信されず、ブラウザ内で完結して動作します。

- tesseract.min.js / worker.min.js: tesseract.js（Apache License 2.0）
- tesseract-core-lstm.js / tesseract-core-lstm.wasm: tesseract.js-core（Apache License 2.0）
- tessdata/eng.traineddata.gz: Tesseract 英語学習済みデータ（Apache License 2.0）

ライセンス全文: https://github.com/naptha/tesseract.js/blob/master/LICENSE
