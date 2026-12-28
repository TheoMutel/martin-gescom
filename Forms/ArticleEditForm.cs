using GestionMsDos.Domain;

namespace GestionMsDos.Forms;

public sealed class ArticleEditForm : Form
{
    private readonly TextBox _code = new();
    private readonly TextBox _familyCode = new();
    private readonly TextBox _barcode = new();
    private readonly TextBox _designation = new();
    private readonly TextBox _notes = new();
    private readonly bool _allowSkip;
    private readonly string _existingNotes;
    private readonly TextBox[] _prices = new TextBox[6];

    public Article? Article { get; private set; }

    public ArticleEditForm(Article? article = null, bool allowSkip = false)
    {
        _allowSkip = allowSkip;
        _existingNotes = article?.Notes ?? string.Empty;
        Text = allowSkip
            ? $"Enregistrer l'article {article?.Code} au catalogue"
            : article is null ? "Nouvel article" : $"Modifier l'article {article.Code}";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(700, 690);
        MinimumSize = new Size(600, 520);
        BackColor = Color.FromArgb(5, 14, 10);
        ForeColor = Color.FromArgb(80, 255, 135);
        Font = new Font("Consolas", 10);
        KeyPreview = true;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 12,
            Padding = new Padding(18)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 175));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 10; i++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 44));
        }
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 55));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);

        AddTextField(layout, 0, "Code article *", _code, 20);
        AddTextField(layout, 1, "Code famille *", _familyCode, 30);
        AddTextField(layout, 2, "Code-barres", _barcode, 50);
        AddTextField(layout, 3, "Désignation *", _designation, 200);
        for (var i = 0; i < _prices.Length; i++)
        {
            var priceInput = new TextBox
            {
                Dock = DockStyle.Left,
                Width = 180,
                BackColor = Color.FromArgb(13, 24, 18),
                ForeColor = Color.FromArgb(80, 255, 135),
                BorderStyle = BorderStyle.FixedSingle
            };
            priceInput.Enter += (_, _) => priceInput.SelectAll();
            _prices[i] = priceInput;
            layout.Controls.Add(new Label
            {
                Text = $"Tarif {i + 1} (€)",
                Dock = DockStyle.Fill,
                TextAlign = ContentAlignment.MiddleLeft
            }, 0, 4 + i);
            layout.Controls.Add(priceInput, 1, 4 + i);
        }
        if (!allowSkip)
        {
            AddTextField(layout, 10, "Note interne", _notes, 2000);
            _notes.Multiline = true;
            _notes.ScrollBars = ScrollBars.Vertical;
        }

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft
        };
        var save = MakeButton(allowSkip ? "[ENTREE] Enregistrer l'article" : "[ENTREE] Enregistrer");
        save.Click += (_, _) => Save();
        var cancel = MakeButton(allowSkip ? "Ne pas enregistrer" : "[ESC] Annuler");
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        actions.Controls.Add(save);
        actions.Controls.Add(cancel);
        layout.Controls.Add(actions, 0, 11);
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
            _notes.Text = article.Notes;
            var values = new[]
            {
                article.Price0, article.Price1, article.Price2,
                article.Price3, article.Price4, article.Price5
            };
            for (var i = 0; i < values.Length; i++)
            {
                _prices[i].Text = values[i] == 0 ? string.Empty : DecimalInput.Format(values[i]);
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

        if (code.Length > 20)
        {
            MessageBox.Show(this, "Le code article doit comporter au maximum 20 caractères.",
                "Code article invalide", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _code.Focus();
            return;
        }

        var prices = new decimal[_prices.Length];
        for (var i = 0; i < _prices.Length; i++)
        {
            if (!DecimalInput.TryParse(_prices[i], out prices[i]) || prices[i] < 0)
            {
                MessageBox.Show(this,
                    $"Le tarif {i} doit être un montant positif ou nul. La virgule et le point sont acceptés.",
                    "Tarif invalide", MessageBoxButtons.OK, MessageBoxIcon.Information);
                _prices[i].Focus();
                return;
            }
        }

        Article = new Article
        {
            Code = code,
            FamilyCode = familyCode,
            Barcode = _barcode.Text,
            Designation = designation,
            Notes = _allowSkip ? _existingNotes : _notes.Text,
            Price0 = prices[0],
            Price1 = prices[1],
            Price2 = prices[2],
            Price3 = prices[3],
            Price4 = prices[4],
            Price5 = prices[5]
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
