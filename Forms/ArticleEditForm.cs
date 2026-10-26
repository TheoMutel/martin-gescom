using GestionMsDos.Domain;

namespace GestionMsDos.Forms;

public sealed class ArticleEditForm : Form
{
    private readonly TextBox _code = new();
    private readonly TextBox _familyCode = new();
    private readonly TextBox _barcode = new();
    private readonly TextBox _designation = new();
    private readonly NumericUpDown[] _prices = new NumericUpDown[6];

    public Article? Article { get; private set; }

    public ArticleEditForm(Article? article = null)
    {
        Text = article is null ? "Nouvel article" : $"Modifier l'article {article.Code}";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(700, 620);
        MinimumSize = new Size(600, 520);
        BackColor = Color.FromArgb(5, 14, 10);
        ForeColor = Color.FromArgb(80, 255, 135);
        Font = new Font("Consolas", 10);
        KeyPreview = true;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 11,
            Padding = new Padding(18)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 175));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 10; i++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        }
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);

        AddTextField(layout, 0, "Code article *", _code, 20);
        AddTextField(layout, 1, "Code famille *", _familyCode, 30);
        AddTextField(layout, 2, "Code-barres", _barcode, 50);
        AddTextField(layout, 3, "Désignation *", _designation, 200);
        for (var i = 0; i < _prices.Length; i++)
        {
            _prices[i] = new NumericUpDown
            {
                Dock = DockStyle.Left,
                Width = 180,
                DecimalPlaces = 2,
                Minimum = 0,
                Maximum = 999999999,
                ThousandsSeparator = true,
                BackColor = Color.FromArgb(13, 24, 18),
                ForeColor = Color.FromArgb(80, 255, 135)
            };
            layout.Controls.Add(new Label
            {
                Text = $"Tarif {i} (€)",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 4 + i);
            layout.Controls.Add(_prices[i], 1, 4 + i);
        }

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft
        };
        var save = MakeButton("[ENTREE] Enregistrer");
        save.Click += (_, _) => Save();
        var cancel = MakeButton("[ESC] Annuler");
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        actions.Controls.Add(save);
        actions.Controls.Add(cancel);
        layout.Controls.Add(actions, 0, 10);
        layout.SetColumnSpan(actions, 2);
        AcceptButton = save;
        CancelButton = cancel;

        if (article is not null)
        {
            _code.Text = article.Code;
            _code.ReadOnly = true;
            _familyCode.Text = article.FamilyCode;
            _barcode.Text = article.Barcode;
            _designation.Text = article.Designation;
            var values = new[]
            {
                article.Price0, article.Price1, article.Price2,
                article.Price3, article.Price4, article.Price5
            };
            for (var i = 0; i < values.Length; i++)
            {
                _prices[i].Value = Math.Clamp(values[i], _prices[i].Minimum, _prices[i].Maximum);
            }
        }

        Shown += (_, _) => _code.Focus();
    }

    private static void AddTextField(TableLayoutPanel layout, int row, string label, TextBox field, int maxLength)
    {
        layout.Controls.Add(new Label
        {
            Text = label,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, row);
        field.Dock = DockStyle.Fill;
        field.MaxLength = maxLength;
        field.BackColor = Color.FromArgb(13, 24, 18);
        field.ForeColor = Color.FromArgb(80, 255, 135);
        field.BorderStyle = BorderStyle.FixedSingle;
        layout.Controls.Add(field, 1, row);
    }

    private void Save()
    {
        var code = _code.Text.Trim();
        var designation = _designation.Text.Trim();
        var familyCode = _familyCode.Text.Trim();
        if (string.IsNullOrWhiteSpace(code)
            || string.IsNullOrWhiteSpace(familyCode)
            || string.IsNullOrWhiteSpace(designation))
        {
            MessageBox.Show(this, "Le code article, le code famille et la désignation sont obligatoires.",
                "Saisie incomplète", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (code.Length is < 16 or > 20 || code.Any(character => !char.IsLetterOrDigit(character)))
        {
            MessageBox.Show(this, "Le code article doit être alphanumérique et comporter de 16 à 20 caractères.",
                "Code article invalide", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (familyCode.Any(character => !char.IsLetterOrDigit(character)))
        {
            MessageBox.Show(this, "Le code famille doit être alphanumérique.",
                "Code famille invalide", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _familyCode.Focus();
            return;
        }

        Article = new Article
        {
            Code = code,
            FamilyCode = familyCode,
            Barcode = _barcode.Text,
            Designation = designation,
            Price0 = _prices[0].Value,
            Price1 = _prices[1].Value,
            Price2 = _prices[2].Value,
            Price3 = _prices[3].Value,
            Price4 = _prices[4].Value,
            Price5 = _prices[5].Value
        };
        DialogResult = DialogResult.OK;
        Close();
    }

    private static Button MakeButton(string text)
    {
        return new Button
        {
            Text = text,
            AutoSize = true,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(5, 14, 10),
            ForeColor = Color.FromArgb(80, 255, 135)
        };
    }
}
