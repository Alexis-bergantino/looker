namespace ValoTracker;

/// <summary>Fenêtre « Nouvelle version » : nouveautés et correctifs de chaque version depuis la tienne, puis Mettre à jour / Plus tard.</summary>
public sealed class UpdateDialog : Form
{
    public bool UpdateNow { get; private set; }

    public UpdateDialog(Updater.Result r, Icon icon)
    {
        Text = "Mise à jour de Looker";
        Size = new Size(620, 560); MinimumSize = new Size(480, 400);
        StartPosition = FormStartPosition.CenterParent;
        BackColor = Theme.Bg; ForeColor = Theme.Text; Font = Theme.Body; Icon = icon;
        Padding = new Padding(24, 16, 24, 16);
        HandleCreated += (_, _) => Theme.DarkTitleBar(this);

        var title = new Label { Text = $"Version {r.Latest} disponible", Font = Theme.Title, ForeColor = Theme.Text, Dock = DockStyle.Top, Height = 42, TextAlign = ContentAlignment.MiddleLeft };
        var sub = new Label { Text = $"Tu as la version {Updater.Current}. Voici ce qui a changé depuis :", ForeColor = Theme.Muted, Dock = DockStyle.Top, Height = 30, TextAlign = ContentAlignment.MiddleLeft };

        // Nouveautés : une section par version, de la plus récente à la plus ancienne
        var text = string.Join("\n\n", (r.Changes ?? new()).Select(c => $"VERSION {c.version}\n{Updater.PlainNotes(c.notes)}"));
        var notes = new RichTextBox
        {
            Dock = DockStyle.Fill, ReadOnly = true, BorderStyle = BorderStyle.None, BackColor = Theme.Surface, ForeColor = Theme.Text,
            Font = Theme.Body, Text = text.Length > 0 ? text : "Pas de notes pour cette version.", DetectUrls = false, ScrollBars = RichTextBoxScrollBars.Vertical
        };
        var notesBox = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Surface, Padding = new Padding(14, 12, 6, 12) };
        notesBox.Controls.Add(notes);
        notes.HandleCreated += (_, _) => Theme.SetWindowTheme(notes.Handle, "DarkMode_Explorer", null);
        // Titres de version en rouge (une fois la fenêtre affichée)
        Shown += (_, _) =>
        {
            int i = 0;
            while ((i = notes.Text.IndexOf("VERSION ", i, StringComparison.Ordinal)) >= 0)
            {
                int end = notes.Text.IndexOf('\n', i); if (end < 0) end = notes.Text.Length;
                notes.Select(i, end - i); notes.SelectionColor = Theme.Red; notes.SelectionFont = Theme.Section;
                i = end;
            }
            notes.Select(0, 0);
        };

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Bottom, Height = 52, FlowDirection = FlowDirection.RightToLeft, BackColor = Theme.Bg, Padding = new Padding(0, 12, 0, 0) };
        var now = new VButton("Mettre à jour maintenant") { Margin = Padding.Empty };
        now.Click += (_, _) => { UpdateNow = true; Close(); };
        var later = new VButton("Plus tard") { Margin = new Padding(0, 0, 10, 0) };
        later.Click += (_, _) => Close();
        var web = new VButton("Voir sur GitHub") { Margin = new Padding(0, 0, 10, 0) };
        web.Click += (_, _) => Updater.OpenReleasesPage();
        buttons.Controls.Add(now);
        buttons.Controls.Add(later);
        buttons.Controls.Add(web);

        Controls.Add(notesBox);
        Controls.Add(buttons);
        Controls.Add(sub);
        Controls.Add(title);
    }
}
