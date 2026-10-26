namespace GestionMsDos.Forms;

public sealed class InvoiceNumberSettingsForm : Form
{
    private readonly NumericUpDown _nextNumber = new();
    private readonly int _year;

    public int NextNumber => decimal.ToInt32(_nextNumber.Value);

    public InvoiceNumberSettingsForm(int year, int nextNumber)
    {
        _year = year;
        Text = $"Prochain numéro de facture - {year}";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(540, 220);
        MinimumSize = new Size(480, 190);
        BackColor = Color.FromArgb(5, 14, 10);
        ForeColor = Color.FromArgb(80, 255, 135);
        Font = new Font("Consolas", 10);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(18)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 240));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);

        layout.Controls.Add(new Label
        {
            Text = $"Prochain numéro de facture {year}",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);
        _nextNumber.Dock = DockStyle.Left;
        _nextNumber.Width = 180;
        _nextNumber.Minimum = 1;
        _nextNumber.Maximum = 999999;
        _nextNumber.Value = Math.Clamp(nextNumber, (int)_nextNumber.Minimum, (int)_nextNumber.Maximum);
        _nextNumber.BackColor = Color.FromArgb(13, 24, 18);
        _nextNumber.ForeColor = Color.FromArgb(80, 255, 135);
        layout.Controls.Add(_nextNumber, 1, 0);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft
        };
        var save = MakeButton("[ENTREE] Enregistrer");
        save.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        var cancel = MakeButton("[ESC] Annuler");
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        actions.Controls.Add(save);
        actions.Controls.Add(cancel);
        layout.Controls.Add(actions, 0, 1);
        layout.SetColumnSpan(actions, 2);
        AcceptButton = save;
        CancelButton = cancel;
    }

    private static Button MakeButton(string text)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(5, 14, 10),
            ForeColor = Color.FromArgb(80, 255, 135),
            Margin = new Padding(0, 0, 8, 0)
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(80, 255, 135);
        return button;
    }
}
