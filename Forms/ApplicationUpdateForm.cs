using GestionMsDos.Services;

namespace GestionMsDos.Forms;

public sealed class ApplicationUpdateForm : Form
{
    public ApplicationUpdateForm(ApplicationUpdateInfo update)
    {
        Text = $"Mise à jour {update.AvailableVersion}";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(700, 440);
        MinimumSize = new Size(600, 360);
        BackColor = Color.FromArgb(5, 14, 10);
        ForeColor = Color.FromArgb(80, 255, 135);
        Font = new Font("Consolas", 10);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(16)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 45));
        Controls.Add(layout);

        layout.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = $"{update.ReleaseName}\nVersion installée : {update.CurrentVersion}  →  {update.AvailableVersion}",
            Font = new Font(Font, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);
        var notes = new TextBox
        {
            Dock = DockStyle.Fill,
            Multiline = true,
            ReadOnly = true,
            ScrollBars = ScrollBars.Vertical,
            BackColor = Color.FromArgb(13, 24, 18),
            ForeColor = ForeColor,
            Text = update.ReleaseNotes.ReplaceLineEndings()
        };
        layout.Controls.Add(notes, 0, 1);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft
        };
        var install = MakeButton("[ENTREE] Télécharger et installer");
        install.Click += (_, _) =>
        {
            DialogResult = DialogResult.Yes;
            Close();
        };
        var later = MakeButton("[ESC] Plus tard");
        later.Click += (_, _) => { DialogResult = DialogResult.No; Close(); };
        actions.Controls.Add(install);
        actions.Controls.Add(later);
        layout.Controls.Add(actions, 0, 2);
        AcceptButton = install;
        CancelButton = later;
    }

    private Button MakeButton(string text) => new()
    {
        Text = text,
        AutoSize = true,
        FlatStyle = FlatStyle.Flat,
        BackColor = BackColor,
        ForeColor = ForeColor
    };
}
