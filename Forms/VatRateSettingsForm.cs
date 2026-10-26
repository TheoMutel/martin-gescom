using GestionMsDos.Data;
using GestionMsDos.Domain;

namespace GestionMsDos.Forms;

public sealed class VatRateSettingsForm : Form
{
    private readonly VatRateRepository _repository;
    private readonly List<(VatRateSetting Setting, NumericUpDown Rate, TextBox Account)> _rows = [];

    public VatRateSettingsForm(VatRateRepository repository)
    {
        _repository = repository;
        Text = "Gestion des taux de T.V.A.";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(760, 420);
        MinimumSize = new Size(700, 380);
        BackColor = Color.FromArgb(5, 14, 10);
        ForeColor = Color.FromArgb(80, 255, 135);
        Font = new Font("Consolas", 11);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(18)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        Controls.Add(layout);

        var title = new Label
        {
            Dock = DockStyle.Fill,
            Text = "GESTION DES TAUX DE T.V.A.",
            BorderStyle = BorderStyle.FixedSingle,
            TextAlign = ContentAlignment.MiddleCenter,
            Font = new Font("Consolas", 15, FontStyle.Bold)
        };
        layout.Controls.Add(title, 0, 0);

        var rates = _repository.GetAll();
        var rows = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 4,
            RowCount = 5,
            CellBorderStyle = TableLayoutPanelCellBorderStyle.Single,
            Padding = new Padding(8)
        };
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 95));
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 32));
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 210));
        rows.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 68));
        rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 36));
        for (var i = 0; i < 4; i++)
        {
            rows.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        }
        AddHeader(rows, 0, "T.V.A.");
        AddHeader(rows, 1, "Taux (%)");
        AddHeader(rows, 2, "Affectation comptable");
        layout.Controls.Add(rows, 0, 1);

        foreach (var setting in rates)
        {
            var row = setting.Slot;
            rows.Controls.Add(new Label
            {
                Text = $"T.V.A. {setting.Slot}",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, row);

            var rate = new NumericUpDown
            {
                DecimalPlaces = 2,
                Minimum = 0,
                Maximum = 100,
                Increment = 0.25m,
                Value = setting.Rate,
                Width = 120,
                Anchor = AnchorStyles.Left
            };
            ConfigureInput(rate);
            rows.Controls.Add(rate, 1, row);

            rows.Controls.Add(new Label
            {
                Text = "Affectation comptable :",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            }, 2, row);

            var account = new TextBox
            {
                Text = setting.AccountingAccount,
                MaxLength = 20,
                Dock = DockStyle.Fill
            };
            ConfigureInput(account);
            rows.Controls.Add(account, 3, row);
            _rows.Add((setting, rate, account));
        }

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false
        };
        var save = MakeButton("[ENTREE] Enregistrer");
        save.Click += (_, _) => Save();
        var cancel = MakeButton("[ESC] Annuler");
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        actions.Controls.Add(save);
        actions.Controls.Add(cancel);
        layout.Controls.Add(actions, 0, 2);
        AcceptButton = save;
        CancelButton = cancel;
    }

    private void Save()
    {
        try
        {
            foreach (var row in _rows)
            {
                row.Setting.Rate = row.Rate.Value;
                row.Setting.AccountingAccount = row.Account.Text.Trim();
                if (string.IsNullOrWhiteSpace(row.Setting.AccountingAccount))
                {
                    MessageBox.Show(this, $"Saisissez le compte comptable du taux {row.Setting.Slot}.",
                        "Affectation requise", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    return;
                }
            }

            _repository.Save(_rows.Select(row => row.Setting).ToList());
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, $"Impossible d'enregistrer les taux de TVA.\n{exception.Message}",
                "Erreur d'enregistrement", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static void AddHeader(TableLayoutPanel layout, int column, string text)
    {
        layout.Controls.Add(new Label
        {
            Text = text,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft,
            Font = new Font("Consolas", 10, FontStyle.Bold)
        }, column, 0);
    }

    private void ConfigureInput(Control input)
    {
        input.BackColor = Color.FromArgb(13, 24, 18);
        input.ForeColor = ForeColor;
        if (input is TextBox textBox)
        {
            textBox.BorderStyle = BorderStyle.FixedSingle;
        }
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
