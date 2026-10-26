using System.ComponentModel;
using GestionMsDos.Data;
using GestionMsDos.Domain;

namespace GestionMsDos.Forms;

public sealed class DeliveryNoteEditForm : Form
{
    private readonly ComboBox _client = new();
    private readonly ComboBox _article = new();
    private readonly ComboBox _priceSelection = new();
    private readonly ComboBox _vatRateSelection = new();
    private readonly CommercialDocumentType _documentType;
    private readonly CommercialDocument? _existingDocument;
    private readonly NumericUpDown _quantity = new();
    private readonly NumericUpDown _unitPrice = new();
    private readonly NumericUpDown _vatRate = new();
    private readonly DataGridView _linesGrid = new();
    private readonly BindingList<CommercialDocumentLine> _lines = [];

    public CommercialDocument? Document { get; private set; }

    public DeliveryNoteEditForm(
        ClientRepository clientRepository,
        ArticleRepository articleRepository,
        CommercialDocumentType documentType = CommercialDocumentType.DeliveryNote,
        CommercialDocument? existingDocument = null)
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
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        Controls.Add(layout);

        var clientRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        var invoiceHasDeliveryNotes = existingDocument?.Type == CommercialDocumentType.Invoice
            && existingDocument.DeliveryNoteNumbers.Count > 0;
        clientRow.Controls.Add(MakeLabel(invoiceHasDeliveryNotes ? "CLIENT (lié aux BL)" : "CLIENT"));
        ConfigureCombo(_client, 440);
        var clients = clientRepository.Search(string.Empty);
        var existingClientIndex = -1;
        if (existingDocument is not null)
        {
            existingClientIndex = clients.FindIndex(client =>
                string.Equals(client.Code, existingDocument.Client.Code, StringComparison.OrdinalIgnoreCase));
            if (existingClientIndex < 0)
            {
                clients.Add(existingDocument.Client);
                existingClientIndex = clients.Count - 1;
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
        _client.DataSource = clients;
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
        _article.DataSource = articles;
        _article.DisplayMember = nameof(Article.Designation);
        _article.Format += (_, e) =>
        {
            if (e.ListItem is Article article)
            {
                e.Value = $"{article.Code} - {article.Designation}";
            }
        };
        _article.SelectedValueChanged += (_, _) => SetArticlePrice();
        entryRow.Controls.Add(_article);
        entryRow.Controls.Add(MakeLabel(" TARIF"));
        ConfigureCombo(_priceSelection, 130);
        _priceSelection.Items.Add("0 - Saisie libre");
        _priceSelection.Items.AddRange(["Tarif 1", "Tarif 2", "Tarif 3", "Tarif 4", "Tarif 5", "Tarif 6"]);
        _priceSelection.SelectedIndex = 0;
        _priceSelection.SelectedIndexChanged += (_, _) => SetArticlePrice();
        entryRow.Controls.Add(_priceSelection);
        entryRow.Controls.Add(MakeLabel(" TVA"));
        ConfigureCombo(_vatRateSelection, 115);
        _vatRateSelection.DataSource = new VatRateRepository().GetAll();
        entryRow.Controls.Add(_vatRateSelection);
        entryRow.Controls.Add(MakeLabel(" QTE"));
        ConfigureNumber(_quantity, 70, 3, 0.001m, 999999999, 1);
        entryRow.Controls.Add(_quantity);
        entryRow.Controls.Add(MakeLabel(" PRIX HT"));
        ConfigureNumber(_unitPrice, 100, 2, 0, 999999999, 0);
        SetArticlePrice();
        entryRow.Controls.Add(_unitPrice);
        layout.Controls.Add(entryRow, 0, 1);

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
        layout.Controls.Add(actions, 0, 3);
        AcceptButton = save;
        CancelButton = cancel;

        if (clients.Count == 0)
        {
            save.Enabled = false;
            MessageBox.Show(this, $"Créez d'abord un client avant de saisir {GetSaveLabel(documentType)}.",
                "Aucun client", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        if (articles.Count == 0)
        {
            addLine.Enabled = false;
            MessageBox.Show(this, $"Créez d'abord des articles avant de saisir {GetSaveLabel(documentType)}.",
                "Aucun article", MessageBoxButtons.OK, MessageBoxIcon.Information);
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
        if (_article.SelectedItem is not Article article)
        {
            return;
        }

        _lines.Add(new CommercialDocumentLine
        {
            ArticleCode = article.Code,
            Designation = article.Designation,
            Quantity = _quantity.Value,
            UnitPriceHt = _unitPrice.Value,
            VatRate = _vatRateSelection.SelectedItem is VatRateSetting vatRate
                ? vatRate.Rate
                : throw new InvalidOperationException("Sélectionnez un taux de TVA.")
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
        if (_article.SelectedItem is Article article)
        {
            if (_priceSelection.SelectedIndex <= 0)
            {
                return;
            }

            var prices = new[]
            {
                article.Price0, article.Price1, article.Price2,
                article.Price3, article.Price4, article.Price5
            };
            _unitPrice.Value = Math.Clamp(
                prices[_priceSelection.SelectedIndex - 1],
                _unitPrice.Minimum,
                _unitPrice.Maximum);
        }
    }

    private void Save(DateTime date)
    {
        if (_client.SelectedItem is not Client client)
        {
            MessageBox.Show(this, "Sélectionnez un client.", "Saisie incomplète",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (_lines.Count == 0)
        {
            MessageBox.Show(this, $"Ajoutez au moins une ligne pour {GetSaveLabel(_documentType)}.", "Saisie incomplète",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        Document = new CommercialDocument
        {
            Id = _existingDocument?.Id ?? 0,
            Type = _documentType,
            Date = date.Date,
            Client = client,
            Lines = _lines.ToList(),
            IsValidated = false,
            PaymentTerms = _existingDocument?.PaymentTerms ?? string.Empty,
            BillingFeeHt = _existingDocument?.BillingFeeHt ?? 0,
            FeeVatRate = _existingDocument?.FeeVatRate ?? 20
        };
        DialogResult = DialogResult.OK;
        Close();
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
        combo.BackColor = Color.FromArgb(13, 24, 18);
        combo.ForeColor = ForeColor;
        combo.FlatStyle = FlatStyle.Flat;
    }

    private void ConfigureNumber(
        NumericUpDown control,
        int width,
        int decimalPlaces,
        decimal minimum,
        decimal maximum,
        decimal value)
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
