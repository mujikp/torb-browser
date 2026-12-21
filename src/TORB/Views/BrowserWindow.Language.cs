namespace TORB.Desktop;
internal sealed partial class BrowserWindow
{
    private static readonly IReadOnlyDictionary<string, string> Japanese = new Dictionary<string, string>
    {
        ["Not permitted"] = "未許可", ["Executed"] = "実行済み", ["Execution failed"] = "実行エラー",
        ["Load failed"] = "取得失敗", ["Loading"] = "読み込み中", ["Not run"] = "未実行",
        ["Size or count limit"] = "容量・件数上限", ["Module unsupported"] = "モジュール非対応",
        ["Save CSS and JS defaults"] = "CSS・JSの設定を保存", ["Reset CSS and JS defaults"] = "CSS・JSの既定を両方OFFに戻す",
        ["Saved"] = "保存済み", ["This page only"] = "今回のみ", ["Allowed by default"] = "既定で許可",
        ["External files"] = "外部ファイル", ["Default permissions"] = "既定に戻す（未許可なら確認）",
        ["Allow domain"] = "このドメインを許可", ["Block domain"] = "このドメインを拒否",
        ["Apply once"] = "今回だけ適用", ["Save and apply"] = "保存して適用",
        ["No external files"] = "外部ファイルはありません", ["Could not read saved permissions"] = "保存した許可設定を読み込めませんでした",
        ["Could not save permissions"] = "許可設定を保存できませんでした",
        ["Allow HTTPS files on this exact host. Saved choices apply across sites. Includes external scripts when JS is on. Script network access stays blocked."] = "許可は同じドメインの全パスに適用します。保存すると次回から他のページでも有効です。JS ONでは外部JSも実行します。JSからの通信は禁止します。",
        ["Prefer local background over site colors"] = "サイトの背景色より端末の背景を優先する", ["Page transparency (%)"] = "ページの透過率 (%)",
        ["New tab"] = "新しいタブ", ["Close tab"] = "タブを閉じる", ["Remove this bookmark"] = "このお気に入りを削除",
        ["Reload"] = "再読み込み", ["Allow HTTPS stylesheets from other hosts"] = "他のホストからのHTTPS CSS取得を許可する",
        ["Stop"] = "中止", ["Apply"] = "適用", ["Reset"] = "初期値", ["Reset reading style"] = "読書表示を初期値に戻す", ["Clear page and history"] = "本文と履歴を消去",
        ["Background focus"] = "背景を優先", ["Page"] = "ページ", ["Background"] = "背景", ["Site"] = "サイト", ["Settings"] = "設定", ["Close"] = "閉じる",
        ["Go"] = "移動", ["Bookmarks"] = "お気に入り", ["Bookmark this page"] = "このページを登録",
        ["Read section"] = "読む範囲", ["Code view"] = "コードビュー", ["Reading focus"] = "読書優先を切替",
        ["Images OFF"] = "画像 OFF", ["Videos OFF"] = "動画 OFF", ["Image"] = "画像", ["Video"] = "動画",
        ["Play"] = "再生", ["Pause"] = "一時停止", ["Sound"] = "音声", ["Next"] = "次へ", ["Previous"] = "前へ", ["Retry"] = "再試行",
        ["No playable videos in this folder"] = "このフォルダには再生できる動画がありません", ["Cannot play this video"] = "この動画を再生できません", ["Skipped unavailable videos"] = "再生できずスキップした動画",
        ["Language"] = "言語", ["Theme"] = "配色", ["Light"] = "明るい", ["Dark"] = "暗い", ["Sepia"] = "セピア",
        ["Choose image"] = "画像を選ぶ", ["Choose image folder"] = "画像フォルダを選ぶ", ["Choose video"] = "動画を選ぶ", ["Choose video folder"] = "動画フォルダを選ぶ", ["Clear background"] = "背景を解除",
        ["Playback order"] = "再生順", ["Sequential"] = "順番", ["Random"] = "ランダム", ["Image hold (seconds)"] = "画像の表示秒数", ["Fade (seconds)"] = "フェード秒数", ["Menu opacity (%)"] = "メニュー下地 (%)",
        ["Font"] = "フォント", ["Font size (pt)"] = "文字サイズ (pt)", ["Letter spacing (pt)"] = "字間 (pt)", ["Line height"] = "行間",
        ["Domain"] = "ドメイン", ["Section to save"] = "保存する範囲", ["Whole page"] = "ページ全体", ["No element selected"] = "要素の指定なし", ["Select an element first"] = "先に要素を選択してください", ["No page open"] = "ページ未表示",
        ["Save this section for this domain"] = "この範囲をドメインに保存", ["Remove selected saved section"] = "選択した保存指定を削除",
        ["Choose an element to read. Save it for this domain in Settings."] = "読む要素を選んでください。ドメインへの保存は設定から行えます。",
        ["Read selected"] = "選択範囲を読む", ["Cancel"] = "キャンセル", ["Select an HTML opening tag"] = "HTMLの開始タグを選択",
        ["Review HTTP references"] = "HTTP参照の確認", ["Allow once"] = "今回のみ許可",
        ["HTTP references were found. These addresses will not be contacted. Allow this captured HTTPS page once?"] = "HTTP参照が見つかりました。参照先には通信しません。取得済みのHTTPS本文を今回のみ表示しますか？",
        ["HTTPS only. HTTP references need your approval for this page. HTTP requests remain blocked. Cookies are never sent or stored. CSS uses the selected connection. Same-host HTTPS stylesheets and s.yimg.jp for www.yahoo.co.jp are allowed. External scripts require domain permission and JS ON. Script network access is blocked."] = "HTTPSのみ。HTTP参照のある本文は毎回確認し、HTTP通信は許可後も遮断します。Cookieは送信・保存しません。CSSは選択中の経路で同一ホストから取得します。www.yahoo.co.jp では s.yimg.jp も許可します。外部JSはドメイン許可とJS ONが必要です。JSからの通信は禁止します。"
    };
    private string T(string english) => Appearance.Language == "ja" && Japanese.TryGetValue(english, out var translated) ? translated : english;
    private void RefreshLanguage()
    {
        foreach (var refresh in localize) refresh();
        stop.Content = T("Stop"); reload.Content = T("Reload");
        Microsoft.UI.Xaml.Controls.ToolTipService.SetToolTip(reload, T("Reload") + " (F5 / Ctrl+R)");
        address.PlaceholderText = Appearance.Language == "ja" ? "HTTPS URL または検索語" : "HTTPS URL or search";
        if (images != null) images.Content = T("Image") + " " + (Appearance.ShowPageImages ? "ON" : "OFF");
        if (videos != null) videos.Content = T("Video") + " " + (Appearance.ShowPageVideos ? "ON" : "OFF");
        RefreshPageTabs(); RefreshBookmarks();
        RefreshExecutionButtons();
        RefreshPlayback(); RefreshSite();
    }
}
