using ProductionApp.Common;
namespace ProductionApp.Modules.Help;

// Обычные WinForms: оглавление, текст и настоящие снимки форм. Браузер не используется.
internal sealed class UserGuideForm : Form
{
    private readonly ListBox navigation = new() { Dock = DockStyle.Fill, HorizontalScrollbar = true, IntegralHeight = false };
    private readonly FlowLayoutPanel page = new() { Dock = DockStyle.Fill, AutoScroll = true,
        FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(14) };
    public UserGuideForm()
    {
        AppTheme.Apply(this); Text = "Руководство пользователя"; ClientSize = new Size(1060, 740);
        var split = new SplitContainer { Size = ClientSize, Dock = DockStyle.Fill, SplitterDistance = 240 };
        split.Panel1.Controls.Add(navigation); split.Panel2.Controls.Add(page); Controls.Add(split);
        navigation.DataSource = GuideContent.Topics; navigation.DisplayMember = nameof(GuideTopic.Title);
        navigation.SelectedIndexChanged += (_, _) => ShowTopic();
        page.SizeChanged += (_, _) => ArrangePage();
        ShowTopic();
    }
    private void ShowTopic()
    {
        if (navigation.SelectedItem is not GuideTopic topic) return;
        foreach (Control control in page.Controls.Cast<Control>().ToArray()) control.Dispose();
        page.Controls.Clear(); page.AutoScrollPosition = Point.Empty;
        page.Controls.Add(UiHelpers.Title(topic.Title));
        int start = 0;
        string currentImage = topic.Image, caption = topic.Title;
        // У каждой объединённой инструкции свой снимок непосредственно после её текста.
        foreach (var part in topic.Parts ?? [])
        {
            int position = topic.Instructions.IndexOf(part.Heading, start, StringComparison.Ordinal);
            if (position < 0) continue;
            AddText(topic.Instructions[start..position]); AddImage(currentImage, caption);
            start = position; currentImage = part.Image; caption = part.Heading;
        }
        AddText(topic.Instructions[start..]); AddImage(currentImage, caption);
        ArrangePage();
    }
    private void AddText(string text)
    {
        if (!string.IsNullOrWhiteSpace(text))
            page.Controls.Add(new Label { Text = text.Trim(), AutoSize = true, Margin = new Padding(0, 4, 0, 16) });
    }
    private void AddImage(string name, string caption)
    {
        string file = Path.Combine(AppContext.BaseDirectory, "GuideImages", name);
        if (!File.Exists(file))
        {
            page.Controls.Add(new Label { Text = "Снимок не найден в папке GuideImages. Проверьте комплект файлов приложения.", AutoSize = true, ForeColor = AppTheme.Error });
            return;
        }
        page.Controls.Add(new Label { Text = "Иллюстрация: " + caption, AutoSize = true, Margin = new Padding(0, 4, 0, 4) });
        using var source = Image.FromFile(file); var image = new Bitmap(source);
        var picture = new PictureBox { Image = image, SizeMode = PictureBoxSizeMode.Zoom, Cursor = Cursors.Hand,
            Margin = new Padding(0, 0, 0, 8), BackColor = Color.White, Tag = name };
        picture.Disposed += (_, _) => image.Dispose();
        picture.Click += (_, _) =>
        {
            using var copy = new Bitmap(image);
            using var viewer = new Form { Text = caption, ClientSize = new Size(1100, 760), StartPosition = FormStartPosition.CenterParent };
            var scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true, BackColor = Color.White };
            scroll.Controls.Add(new PictureBox { Image = copy, SizeMode = PictureBoxSizeMode.AutoSize });
            viewer.Controls.Add(scroll);
            viewer.ShowDialog(this);
        };
        page.Controls.Add(picture);
        page.Controls.Add(new Label { Text = "Нажмите на снимок, чтобы открыть его крупнее.", AutoSize = true });
    }
    private void ArrangePage()
    {
        int width = Math.Max(180, page.ClientSize.Width - page.Padding.Horizontal - SystemInformation.VerticalScrollBarWidth - 8);
        page.SuspendLayout();
        foreach (Control control in page.Controls)
        {
            control.MaximumSize = new Size(width, 0);
            if (control is PictureBox { Image: not null } picture)
            {
                picture.MaximumSize = Size.Empty;
                double scale = Math.Min(1, Math.Min(Math.Min(width, 480.0) / picture.Image.Width, 300.0 / picture.Image.Height));
                picture.Size = new Size((int)(picture.Image.Width * scale), (int)(picture.Image.Height * scale));
            }
        }
        page.ResumeLayout(true);
    }
}
