namespace TORB;

internal sealed class HttpReferenceReviewForm : Form
{
    internal TextBox ReferenceList
    {
        get;
    }
    internal Button ApproveButton
    {
        get;
    }
    internal Button DeclineButton
    {
        get;
    }

    internal HttpReferenceReviewForm(HttpReferenceReviewRequiredException review, ThemePalette palette)
    {
        Text = "HTTP参照の確認";
        ClientSize = new Size(760, 440);
        MinimumSize = new Size(620, 360);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        MaximizeBox = false;
        MinimizeBox = false;
        Font = new Font("Yu Gothic UI", 10);
        BackColor = palette.Chrome;
        ForeColor = palette.Text;
        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, RowCount = 4, ColumnCount = 1, Padding = new Padding(18) };
        layout.RowStyles.Add(new(SizeType.Absolute, 74));
        layout.RowStyles.Add(new(SizeType.Percent, 100));
        layout.RowStyles.Add(new(SizeType.Absolute, 60));
        layout.RowStyles.Add(new(SizeType.Absolute, 44));
        layout.Controls.Add(new Label { Text = "このHTTPSページで次のHTTP参照を検出しました。\nページ: " + review.PageUrl, Dock = DockStyle.Fill, AutoEllipsis = true }, 0, 0);
        ReferenceList = new TextBox { AccessibleName = "検出したHTTP URL", Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Both, WordWrap = false, Dock = DockStyle.Fill, BackColor = palette.Surface, ForeColor = palette.Text, Text = string.Join(Environment.NewLine, review.References) };
        layout.Controls.Add(ReferenceList, 0, 1);
        layout.Controls.Add(new Label { Text = "内容を確認して、今回のページを表示するか選んでください。\nHTTP先への通信・サイトのスクリプト等は実行しません。許可は保存しません。", Dock = DockStyle.Fill, Padding = new Padding(0, 8, 0, 0) }, 0, 2);
        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        DeclineButton = new Button { BackColor = palette.Surface, ForeColor = palette.Text, FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, Text = "表示しない", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(120, 34) };
        ApproveButton = new Button { BackColor = palette.Surface, ForeColor = palette.Text, FlatStyle = FlatStyle.Flat, UseVisualStyleBackColor = false, Text = "今回のページを表示", DialogResult = DialogResult.OK, AutoSize = true, MinimumSize = new Size(180, 34) };
        actions.Controls.Add(DeclineButton);
        actions.Controls.Add(ApproveButton);
        layout.Controls.Add(actions, 0, 3);
        Controls.Add(layout);
        AcceptButton = DeclineButton;
        CancelButton = DeclineButton;
    }
}
