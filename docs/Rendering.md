# 動画背景と本文の合成

## 0.2.3で残った問題

動画背景の上にRichEdit本文を合成する際、スクロールごとにWM_SETREDRAWで更新を止め、画面全体の文字を取り直していた。WM_SETREDRAW(FALSE)はWS_VISIBLEを外す。独立した子ウィンドウと親の背景合成に加え、ネイティブのスクロールが画素を直接移動する経路もある。

完成後の画面を採取するだけでは、途中フレームの背景ずれ・文字の消失を検出できなかった。旧試験はGetPixelの失敗値CLR_INVALIDを許容していたため、画素を読めていない状態も通過していた。この許容を削除し、実際に表示を所有するCanvasを採取する。回帰テストではスクロール通知中の可視状態と背景画素も確認する。

## 0.2.4の方式

- ITextDocument::Freeze/UnfreezeでRichEditの更新をまとめる。HWNDは可視のまま維持する。
- 表示は別の不透明なReaderCanvasで所有し、RichEditの直接画面スクロールはその背後へクリップする。背景・文字の合成が完了したフレームだけを表示する。CanvasはHTTRANSPARENTを返し、マウス・選択・リンク・フォーカスは元のRichEditへ渡す。スクロールバーは覆わない。
- 中途半端なWM_PAINTは提示せず、スクロール完了後に描画キューへ登録する。連続入力は一回の合成へまとめる。
- 文字と縁取りを事前乗算アルファのビットマップで保持する。通常の縦スクロールでは画素を移動し、露出部分とクリップ境界だけを作り直す。
- 背景と文字を一枚のバッファで合成してから提示する。ウィンドウ全体のWS_EX_COMPOSITEDには依存しない。
- 書式、拡大率、選択、文書、横位置、サイズの変更時はキャッシュを破棄する。文字配置とヒット判定は標準RichEditに委ねる。

これはGDIによる部分更新であり、DirectCompositionのGPU描画へ移行したものではない。OS・GPU・動画・ウィンドウサイズ・負荷により処理時間は変わる。テスト結果は配布物のrelease-manifest.jsonに記録する。

## 公式資料

- [WM_SETREDRAWのWS_VISIBLEへの影響](https://learn.microsoft.com/windows/win32/gdi/wm-setredraw)
- [WS_EX_COMPOSITEDとスクロール応答の注意点](https://devblogs.microsoft.com/oldnewthing/20171018-00/?p=97245)
- [ITextDocument::Freeze](https://learn.microsoft.com/windows/win32/api/tom/nf-tom-itextdocument-freeze)
- [ITextDocument::Unfreeze](https://learn.microsoft.com/windows/win32/api/tom/nf-tom-itextdocument-unfreeze)
- [Visual layer: GPUでの保持型合成](https://learn.microsoft.com/windows/apps/develop/composition/visual-layer)
- [Windowless RichEdit](https://learn.microsoft.com/windows/win32/controls/about-windowless-rich-edit-controls)

将来GPU合成を導入する場合も、動画と文字を別々に保持し、同一フレームで合成する。文字配置・リンク判定・DPI・日本語・メディア・アクセシビリティの互換検証が必要であり、単にGPUを有効にすれば解決するという扱いにはしない。
