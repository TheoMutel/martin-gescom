using System.ComponentModel;
using System.Globalization;
using GestionMsDos.Data;
using GestionMsDos.Domain;

namespace GestionMsDos.Forms;

public sealed class DeliveryNoteEditForm : Form
{
    private readonly ComboBox _client = new();
    private readonly ComboBox _article = new();
    private readonly ComboBox _priceSelection = new();
    private readonly ComboBox _vatRateSelection = new();
    private readonly TextBox _unitPrice = new();
    private readonly CommercialDocumentType _documentType;
    private readonly CommercialDocument? _existingDocument;
    private readonly Action<CommercialDocument>? _printDocument;
    private readonly BindingList<Article> _articles = [];
    private readonly List<Client> _clients = [];
    private readonly NumericUpDown _quantity = new();
    private readonly DataGridView _linesGrid = new();
    private readonly BindingList<CommercialDocumentLine> _lines = [];
    private Article? _manualArticle;

    private sealed record TariffOption(string Label, decimal? Price)
    {
        public override string ToString() => Price is decimal value
            ? $"{Label} - {value.ToString("N2", CultureInfo.GetCultureInfo("fr-FR"))} €"
            : Label;
    }

    public CommercialDocument? Document { get; private set; }
    public bool WasClosedAsDraft { get; private set; }

    public DeliveryNoteEditForm(
        ClientRepository clientRepository,
        ArticleRepository articleRepository,
        CommercialDocumentType documentType = CommercialDocumentType.DeliveryNote,
        CommercialDocument? existingDocument = null,
        Action<CommercialDocument>? printDocument = null)
    {
        if (documentType is not (CommercialDocumentType.DeliveryNote
            or CommercialDocumentType.Invoice
            or CommercialDocumentType.CreditNote
            or CommercialDocumentType.Quote))
        {
            throw new ArgumentOutOfRangeException(nameof(documentType));
        }

        _documentType = documentType;
        _existingDocument = existingDocument;
        _printDocument = printDocument;
        if (existingDocument is not null
            && (existingDocument.Type != documentType || existingDocument.IsValidated))
        {
            throw new ArgumentException("Le document à modifier doit être un brouillon du type choisi.", nameof(existingDocument));
        }
        var documentLabel = GetDocumentLabel(documentType);
        Text = documentType switch
        {
            _ when existingDocument is not null => $"Modifier {documentLabel}",
            CommercialDocumentType.Invoice => "Nouvelle facture",
            CommercialDocumentType.CreditNote => "Nouvel avoir",
            _ => $"Nouveau {documentLabel}"
        };
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1120, 700);
        MinimumSize = new Size(900, 580);
        BackColor = Color.FromArgb(5, 14, 10);
        ForeColor = Color.FromArgb(80, 255, 135);
        Font = new Font("Consolas", 10);
        KeyPreview = true;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(14)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 82));
        Controls.Add(layout);

        var clientRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        var invoiceHasDeliveryNotes = existingDocument?.Type == CommercialDocumentType.Invoice
            && existingDocument.DeliveryNoteNumbers.Count > 0;
        clientRow.Controls.Add(MakeLabel(invoiceHasDeliveryNotes ? "CLIENT (lié aux BL)" : "CLIENT"));
        ConfigureCombo(_client, 440);
        var clients = clientRepository.Search(string.Empty);
        _clients.AddRange(clients);
        var existingClientIndex = -1;
        if (existingDocument is not null)
        {
            existingClientIndex = clients.FindIndex(client =>
                string.Equals(client.Code, existingDocument.Client.Code, StringComparison.OrdinalIgnoreCase));
            if (existingClientIndex < 0)
            {
                _clients.Add(existingDocument.Client);
                existingClientIndex = _clients.Count - 1;
            }
        }
        _client.DisplayMember = nameof(Client.Name);
        _client.ValueMember = nameof(Client.Code);
        _client.Format += (_, e) =>
        {
            if (e.ListItem is Client client)
            {
                e.Value = $"{client.Code} - {client.Name}";
            }
        };
        _client.DataSource = _clients;
        ConfigureCodeAutocomplete(_client, _clients.Select(client => $"{client.Code} - {client.Name}"));
        clientRow.Controls.Add(_client);
        clientRow.Controls.Add(MakeLabel("    DATE"));
        var date = new DateTimePicker { Width = 150, Format = DateTimePickerFormat.Short };
        if (existingDocument is not null)
        {
            _client.Enabled = !invoiceHasDeliveryNotes;
            date.Value = existingDocument.Date;
            Shown += (_, _) => _client.SelectedIndex = existingClientIndex;
        }
        clientRow.Controls.Add(date);
        layout.Controls.Add(clientRow, 0, 0);

        var entryRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        entryRow.Controls.Add(MakeLabel("ARTICLE"));
        ConfigureCombo(_article, 300);
        var articles = articleRepository.Search(string.Empty);
        foreach (var article in articles)
        {
            _articles.Add(article);
        }
        _article.DisplayMember = nameof(Article.Designation);
        _article.Format += (_, e) =>
        {
            if (e.ListItem is Article article)
            {
                e.Value = $"{article.Code} - {article.Designation}";
            }
        };
        _article.DataSource = _articles;
        ConfigureCodeAutocomplete(_article, _articles.SelectMany(article =>
            new[] { $"{article.Code} - {article.Designation}", article.Code, article.Designation }));
        _article.SelectedValueChanged += (_, _) =>
        {
            _manualArticle = null;
            SetArticlePrice();
        };
        entryRow.Controls.Add(_article);
        entryRow.Controls.Add(MakeLabel(" TARIF"));
        ConfigureCombo(_priceSelection, 130);
        entryRow.Controls.Add(_priceSelection);
        entryRow.Controls.Add(MakeLabel(" TVA"));
        ConfigureCombo(_vatRateSelection, 115);
        _vatRateSelection.DataSource = new VatRateRepository().GetAll();
        entryRow.Controls.Add(_vatRateSelection);
        entryRow.Controls.Add(MakeLabel(" QTE"));
        ConfigureNumber(_quantity, 70, 3, 0.001m, 999999999, 1);
        entryRow.Controls.Add(_quantity);
        entryRow.Controls.Add(MakeLabel(" PRIX HT"));
        _unitPrice.Width = 100;
        ConfigureTextBox(_unitPrice);
        _unitPrice.Enter += (_, _) => _unitPrice.SelectAll();
        _unitPrice.Text = string.Empty;
        entryRow.Controls.Add(_unitPrice);
        layout.Controls.Add(entryRow, 0, 1);
        _priceSelection.SelectedIndexChanged += OnTariffSelected;
        SetArticlePrice();

        ConfigureGrid();
        _linesGrid.DataSource = _lines;
        if (existingDocument is not null)
        {
            foreach (var line in existingDocument.Lines)
            {
                _lines.Add(line);
            }
        }
        layout.Controls.Add(_linesGrid, 0, 2);

        var actionLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2
        };
        actionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        actionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        var utilityActions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        utilityActions.Controls.Add(MakeLabel("Article absent : saisissez son code; sa fiche sera proposée à l'enregistrement."));
        var print = MakeButton("[IMPRIMER] Brouillon");
        print.Click += (_, _) => PrintCurrentDraft(date.Value);
        utilityActions.Controls.Add(print);
        actionLayout.Controls.Add(utilityActions, 0, 0);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false
        };
        var save = MakeButton($"[ENTREE] Enregistrer {GetSaveLabel(documentType)}");
        save.Click += (_, _) => Save(date.Value);
        var cancel = MakeButton("[ESC] Annuler");
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        var addLine = MakeButton("[+] Ajouter ligne");
        addLine.Click += (_, _) => AddLine();
        var remove = MakeButton("[-] Retirer ligne");
        remove.Click += (_, _) => RemoveLine();
        actions.Controls.Add(save);
        actions.Controls.Add(cancel);
        actions.Controls.Add(addLine);
        actions.Controls.Add(remove);
        actionLayout.Controls.Add(actions, 0, 1);
        layout.Controls.Add(actionLayout, 0, 3);
        AcceptButton = save;
        CancelButton = cancel;
        FormClosing += (_, e) =>
        {
            if (e.CloseReason != CloseReason.UserClosing
                || DialogResult != DialogResult.None)
            {
                return;
            }

            if (TryBuildDocument(date.Value, out var draft))
            {
                Document = draft;
                WasClosedAsDraft = true;
            }
            else if (MessageBox.Show(this,
                         "Ce brouillon incomplet ne peut pas être enregistré. Fermer sans enregistrer ?",
                         "Brouillon non enregistré",
                         MessageBoxButtons.YesNo,
                         MessageBoxIcon.Warning) != DialogResult.Yes)
            {
                e.Cancel = true;
            }
            else
            {
                DialogResult = DialogResult.Cancel;
            }
        };

        if (clients.Count == 0)
        {
            save.Enabled = false;
            MessageBox.Show(this, $"Créez d'abord un client avant de saisir {GetSaveLabel(documentType)}.",
                "Aucun client", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        if (articles.Count == 0)
        {
            addLine.Enabled = true;
        }
    }

    private void ConfigureGrid()
    {
        _linesGrid.Dock = DockStyle.Fill;
        _linesGrid.ReadOnly = true;
        _linesGrid.AllowUserToAddRows = false;
        _linesGrid.AllowUserToDeleteRows = false;
        _linesGrid.MultiSelect = false;
        _linesGrid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _linesGrid.AutoGenerateColumns = false;
        _linesGrid.BackgroundColor = BackColor;
        _linesGrid.GridColor = Color.FromArgb(28, 75, 48);
        _linesGrid.EnableHeadersVisualStyles = false;
        _linesGrid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(0, 65, 75);
        _linesGrid.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(0, 235, 245);
        _linesGrid.DefaultCellStyle.BackColor = BackColor;
        _linesGrid.DefaultCellStyle.ForeColor = ForeColor;
        _linesGrid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(20, 80, 45);
        _linesGrid.DefaultCellStyle.SelectionForeColor = Color.White;
        AddColumn("Référence", nameof(CommercialDocumentLine.ArticleCode), 150);
        AddColumn("Désignation", nameof(CommercialDocumentLine.Designation), 390);
        AddColumn("Quantité", nameof(CommercialDocumentLine.Quantity), 100);
        AddColumn("Prix unitaire HT", nameof(CommercialDocumentLine.UnitPriceHt), 150, "N2");
        AddColumn("TVA %", nameof(CommercialDocumentLine.VatRate), 90, "N2");
        AddColumn("Total HT", nameof(CommercialDocumentLine.TotalHt), 150, "N2");
    }

    private void AddColumn(string title, string property, int width, string? format = null)
    {
        _linesGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = title,
            DataPropertyName = property,
            Width = width,
            DefaultCellStyle = format is null ? new DataGridViewCellStyle() : new DataGridViewCellStyle { Format = format }
        });
    }

    private void AddLine()
    {
        var article = ResolveArticle(out var ambiguous);
        if (article is null && !ambiguous)
        {
            article = CreateUncataloguedLineArticle(_article.Text);
        }
        if (article is null)
        {
            MessageBox.Show(this, ambiguous
                    ? "Plusieurs articles commencent par ce code. Choisissez l'article souhaité dans la liste."
                    : "Sélectionnez un article du catalogue ou saisissez un code article.",
                "Article requis", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _article.Focus();
            return;
        }

        if (!DecimalInput.TryParse(_unitPrice, out var unitPrice) || unitPrice < 0)
        {
            MessageBox.Show(this, "Le prix doit être un montant positif ou nul. La virgule et le point sont acceptés.",
                "Prix invalide", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _unitPrice.Focus();
            return;
        }
        if (_vatRateSelection.SelectedItem is not VatRateSetting vatRate)
        {
            MessageBox.Show(this, "Sélectionnez un taux de TVA.", "TVA requise",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            _vatRateSelection.Focus();
            return;
        }

        _lines.Add(new CommercialDocumentLine
        {
            ArticleCode = article.Code,
            FamilyCode = article.FamilyCode,
            Designation = article.Designation,
            Quantity = _quantity.Value,
            UnitPriceHt = unitPrice,
            VatRate = vatRate.Rate
        });
        _quantity.Value = 1;
        _linesGrid.CurrentCell = _linesGrid.Rows[^1].Cells[0];
    }

    private void RemoveLine()
    {
        if (_linesGrid.CurrentRow?.DataBoundItem is CommercialDocumentLine line)
        {
            _lines.Remove(line);
        }
    }

    private void SetArticlePrice()
    {
        var article = _manualArticle ?? _article.SelectedItem as Article;
        _priceSelection.Items.Clear();
        _priceSelection.Items.Add(new TariffOption("0 - Saisie libre", null));
        if (article is not null)
        {
            var prices = new[]
            {
                article.Price0, article.Price1, article.Price2,
                article.Price3, article.Price4, article.Price5
            };
            for (var index = 0; index < prices.Length; index++)
            {
                _priceSelection.Items.Add(new TariffOption($"Tarif {index + 1}", prices[index]));
            }
        }
        _priceSelection.SelectedIndex = 0;
        _unitPrice.Clear();
    }

    private Article? ResolveArticle(out bool ambiguous)
    {
        ambiguous = false;
        var entered = _article.Text.Trim();
        if (_manualArticle is not null
            && string.Equals(entered, $"{_manualArticle.Code} - {_manualArticle.Designation}", StringComparison.OrdinalIgnoreCase))
        {
            return _manualArticle;
        }
        var exactCode = _articles.FirstOrDefault(article =>
            string.Equals(entered, article.Code, StringComparison.OrdinalIgnoreCase));
        if (exactCode is not null)
        {
            _article.SelectedItem = exactCode;
            return exactCode;
        }
        var exactDesignationMatches = _articles.Where(article =>
            string.Equals(entered, article.Designation, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
        if (exactDesignationMatches.Count == 1)
        {
            _article.SelectedItem = exactDesignationMatches[0];
            return exactDesignationMatches[0];
        }
        if (exactDesignationMatches.Count > 1)
        {
            ambiguous = true;
            _article.DroppedDown = true;
            return null;
        }
        if (_article.SelectedItem is Article selected
            && string.Equals(entered, $"{selected.Code} - {selected.Designation}", StringComparison.OrdinalIgnoreCase))
        {
            return selected;
        }

        var code = entered.Split(" - ", 2, StringSplitOptions.None)[0].Trim();
        var exact = _articles.FirstOrDefault(article =>
            string.Equals(article.Code, code, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
        {
            _article.SelectedItem = exact;
            return exact;
        }

        var matching = _articles.Where(article =>
            article.Code.StartsWith(code, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
        if (matching.Count == 1)
        {
            _article.SelectedItem = matching[0];
            return matching[0];
        }
        if (matching.Count > 1)
        {
            ambiguous = true;
            _article.DroppedDown = true;
        }
        return null;
    }

    private Article? CreateUncataloguedLineArticle(string entered)
    {
        var code = entered.Trim();
        if (code.Length == 0)
        {
            return null;
        }
        if (code.Length > 20)
        {
            MessageBox.Show(this,
                "Aucun article ne correspond à cette désignation. Choisissez un article proposé ou saisissez son code (20 caractères maximum).",
                "Article introuvable", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return null;
        }

        _manualArticle = new Article
        {
            Code = code,
            Designation = code
        };
        var priceText = _unitPrice.Text;
        SetArticlePrice();
        _unitPrice.Text = priceText;
        _article.Text = code;
        return _manualArticle;
    }

    private Client? ResolveClient()
    {
        var entered = _client.Text.Trim();
        if (entered.Length == 0)
        {
            return null;
        }

        if (_client.SelectedItem is Client selected
            && (string.Equals(entered, selected.Code, StringComparison.OrdinalIgnoreCase)
                || string.Equals(entered, selected.Name, StringComparison.OrdinalIgnoreCase)
                || string.Equals(entered, $"{selected.Code} - {selected.Name}", StringComparison.OrdinalIgnoreCase)))
        {
            return selected;
        }

        var code = entered.Contains(" - ", StringComparison.Ordinal)
            ? entered.Split(" - ", 2, StringSplitOptions.None)[0].Trim()
            : entered;
        var exact = _clients.FirstOrDefault(client =>
            string.Equals(client.Code, code, StringComparison.OrdinalIgnoreCase));
        if (exact is not null)
        {
            _client.SelectedItem = exact;
            return exact;
        }

        var exactNameMatches = _clients.Where(client =>
            string.Equals(client.Name, entered, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
        if (exactNameMatches.Count == 1)
        {
            _client.SelectedItem = exactNameMatches[0];
            return exactNameMatches[0];
        }

        var matching = _clients.Where(client =>
            client.Code.StartsWith(code, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
        if (matching.Count == 1)
        {
            _client.SelectedItem = matching[0];
            return matching[0];
        }
        if (matching.Count > 1)
        {
            _client.DroppedDown = true;
            MessageBox.Show(this, "Plusieurs codes commencent ainsi. Choisissez le client souhaité dans la liste.",
                "Plusieurs clients", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        return null;
    }

    private void PrintCurrentDraft(DateTime date)
    {
        if (_printDocument is null)
        {
            MessageBox.Show(this, "L'impression n'est pas disponible dans cette fenêtre.",
                "Impression indisponible", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!TryBuildDocument(date, out var document))
        {
            return;
        }

        try
        {
            _printDocument(document);
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, $"Impossible d'imprimer le brouillon.\n{exception.Message}",
                "Erreur d'impression", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void Save(DateTime date)
    {
        if (!TryBuildDocument(date, out var document))
        {
            return;
        }

        Document = document;
        DialogResult = DialogResult.OK;
        Close();
    }

    private bool TryBuildDocument(DateTime date, out CommercialDocument document)
    {
        var client = ResolveClient();
        if (client is null)
        {
            MessageBox.Show(this, "Choisissez un client dans la liste.",
                "Client requis", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _client.Focus();
            document = null!;
            return false;
        }
        if (_lines.Count == 0)
        {
            MessageBox.Show(this, $"Ajoutez au moins une ligne pour {GetSaveLabel(_documentType)}.",
                "Saisie incomplète", MessageBoxButtons.OK, MessageBoxIcon.Information);
            document = null!;
            return false;
        }

        document = new CommercialDocument
        {
            Id = _existingDocument?.Id ?? 0,
            Type = _documentType,
            Date = date.Date,
            Client = client,
            Number = _existingDocument?.Number ?? string.Empty,
            Lines = _lines.ToList(),
            IsValidated = false,
            PaymentTerms = _existingDocument?.PaymentTerms ?? string.Empty,
            BillingFeeHt = _existingDocument?.BillingFeeHt ?? 0,
            FeeVatRate = _existingDocument?.FeeVatRate ?? 20
        };
        return true;
    }

    private static Label MakeLabel(string text)
    {
        return new Label { Text = text, AutoSize = true, Padding = new Padding(0, 8, 4, 0) };
    }

    private static string GetDocumentLabel(CommercialDocumentType documentType)
    {
        return documentType switch
        {
            CommercialDocumentType.Invoice => "facture",
            CommercialDocumentType.DeliveryNote => "bon de livraison",
            CommercialDocumentType.CreditNote => "avoir",
            CommercialDocumentType.Quote => "devis",
            _ => throw new ArgumentOutOfRangeException(nameof(documentType))
        };
    }

    private static string GetSaveLabel(CommercialDocumentType documentType)
    {
        return documentType switch
        {
            CommercialDocumentType.Invoice => "la facture",
            CommercialDocumentType.DeliveryNote => "le bon de livraison",
            CommercialDocumentType.CreditNote => "l'avoir",
            CommercialDocumentType.Quote => "le devis",
            _ => throw new ArgumentOutOfRangeException(nameof(documentType))
        };
    }

    private void ConfigureCombo(ComboBox combo, int width)
    {
        combo.Width = width;
        combo.DropDownStyle = ComboBoxStyle.DropDownList;
        combo.AutoCompleteMode = AutoCompleteMode.None;
        combo.AutoCompleteSource = AutoCompleteSource.ListItems;
        combo.BackColor = Color.FromArgb(13, 24, 18);
        combo.ForeColor = ForeColor;
        combo.FlatStyle = FlatStyle.Flat;
    }

    private static void ConfigureCodeAutocomplete(ComboBox combo, IEnumerable<string> values)
    {
        var source = new AutoCompleteStringCollection();
        source.AddRange(values.ToArray());
        combo.DropDownStyle = ComboBoxStyle.DropDown;
        combo.AutoCompleteCustomSource = source;
        combo.AutoCompleteMode = AutoCompleteMode.Suggest;
        combo.AutoCompleteSource = AutoCompleteSource.CustomSource;
    }

    private void ConfigureTextBox(TextBox textBox)
    {
        textBox.BackColor = Color.FromArgb(13, 24, 18);
        textBox.ForeColor = ForeColor;
        textBox.BorderStyle = BorderStyle.FixedSingle;
    }

    private void ConfigureNumber(NumericUpDown control, int width, int decimalPlaces, decimal minimum, decimal maximum, decimal value)
    {
        control.Width = width;
        control.DecimalPlaces = decimalPlaces;
        control.Minimum = minimum;
        control.Maximum = maximum;
        control.Value = value;
        control.ThousandsSeparator = true;
        control.BackColor = Color.FromArgb(13, 24, 18);
        control.ForeColor = ForeColor;
    }

    private void OnTariffSelected(object? sender, EventArgs e)
    {
        if (_priceSelection.SelectedItem is TariffOption { Price: decimal price })
        {
            _unitPrice.Text = DecimalInput.Format(price);
        }
        else
        {
            _unitPrice.Clear();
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
