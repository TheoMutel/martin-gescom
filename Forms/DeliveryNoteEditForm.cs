using System.ComponentModel;
using System.Globalization;
using GestionMsDos.Data;
using GestionMsDos.Domain;
using GestionMsDos.Services;

namespace GestionMsDos.Forms;

public sealed class DeliveryNoteEditForm : FullscreenForm
{
    private readonly ComboBox _client = new();
    private readonly ComboBox _article = new();
    private readonly ComboBox _articleDescription = new();
    private readonly Button _priceSelection = new();
    private readonly List<TariffOption> _tariffs = [];
    private int _selectedTariffIndex;
    private bool _applyingTariff;
    private readonly ComboBox _vatRateSelection = new();
    private readonly TextBox _ttcPrice = new();
    private readonly TextBox _unitPrice = new();
    private readonly TextBox _quantity = new();
    private readonly Label _totalHtLabel = new();
    private readonly CommercialDocumentType _documentType;
    private readonly CommercialDocument? _existingDocument;
    private readonly Action<CommercialDocument, IWin32Window>? _printDocument;
    private readonly BindingList<Article> _articles = [];
    private readonly List<Client> _clients = [];
    private readonly DataGridView _linesGrid = new();
    private readonly BindingList<CommercialDocumentLine> _lines = [];
    private readonly Dictionary<string, string> _deliveryNumberChanges = new(StringComparer.Ordinal);
    private Article? _manualArticle;
    private bool _updatingPrices;
    private bool _ttcPriceIsSource;
    private bool _searchingArticleDescription;
    private string? _articleSearchText;
    private (string Code, string Designation)? _quantityWarningAcknowledgedLine;
    private bool _closingAfterSave;
    private string? _previewDraftNumber;
    private readonly bool _cashSale;
    private readonly Action<CommercialDocument>? _completeCashSale;
    private readonly TextBox _cashName = new();
    private readonly TextBox _cashAddress = new();
    private readonly ComboBox _invoiceCategory = new();

    private sealed record TariffOption(string Label, decimal? Price)
    {
        public override string ToString() => Price is decimal value
            ? $"{value.ToString("N2", CultureInfo.GetCultureInfo("fr-FR"))} €"
            : Label;
    }

    private sealed record VatRateOption(string Label, decimal? Rate)
    {
        public override string ToString() => Label;
    }

    public CommercialDocument? Document { get; private set; }
    public bool WasClosedAsDraft { get; private set; }
    public IReadOnlyDictionary<string, string> DeliveryNumberChanges => _deliveryNumberChanges;
    public bool? InvoiceFromDeliveryNotes => _invoiceCategory.Items.Count == 0
        ? null : _invoiceCategory.SelectedIndex == 1;

    protected override bool ProcessDialogKey(Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }
        if (keyData == Keys.Tab)
        {
            var entryControls = new Control[]
            {
                _article, _articleDescription, _priceSelection, _vatRateSelection, _quantity, _ttcPrice, _unitPrice
            };
            for (var index = 0; index < entryControls.Length; index++)
            {
                if (!entryControls[index].ContainsFocus)
                {
                    continue;
                }

                if (index <= 1 && HasPendingArticle())
                {
                    var article = ResolveArticle(out var ambiguous);
                    if (ambiguous)
                    {
                        MessageBox.Show(this,
                            "Plusieurs articles correspondent à cette recherche. Choisissez l'article souhaité dans la liste.",
                            "Article ambigu", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        (_searchingArticleDescription ? _articleDescription : _article).DroppedDown = true;
                        return true;
                    }

                    if (article is not null && !ReferenceEquals(article, _manualArticle))
                    {
                        _manualArticle = null;
                        _article.SelectedItem = article;
                        SetArticlePrice();
                    }
                    else if (article is null)
                    {
                        CreateUncataloguedLineArticle(PendingArticleText());
                    }

                    var articleDesignation = article?.Designation ?? _manualArticle?.Designation;
                    if (articleDesignation is not null && IsDateDesignation(articleDesignation))
                    {
                        _quantity.Clear();
                        _vatRateSelection.SelectedIndex = 0;
                        _ttcPrice.Clear();
                        _unitPrice.Clear();
                    }
                }

                if (index == entryControls.Length - 1)
                {
                    AddLine();
                }
                else
                {
                    entryControls[index + 1].Focus();
                }

                return true;
            }
        }

        return base.ProcessDialogKey(keyData);
    }

    public DeliveryNoteEditForm(
        ClientRepository clientRepository,
        ArticleRepository articleRepository,
        CommercialDocumentType documentType = CommercialDocumentType.DeliveryNote,
        CommercialDocument? existingDocument = null,
        Action<CommercialDocument, IWin32Window>? printDocument = null,
        bool cashSale = false,
        VatRateRepository? vatRateRepository = null,
        Action<CommercialDocument>? completeCashSale = null)
    {
        if (documentType is not (CommercialDocumentType.DeliveryNote
            or CommercialDocumentType.Invoice
            or CommercialDocumentType.CreditNote
            or CommercialDocumentType.Quote))
        {
            throw new ArgumentOutOfRangeException(nameof(documentType));
        }

        _documentType = documentType;
        if (cashSale && (documentType != CommercialDocumentType.Invoice || existingDocument is not null))
        {
            throw new ArgumentException("La vente comptant doit être une nouvelle facture.", nameof(cashSale));
        }
        _cashSale = cashSale;
        _completeCashSale = completeCashSale;
        if (cashSale && completeCashSale is null)
            throw new ArgumentNullException(nameof(completeCashSale));
        _existingDocument = existingDocument;
        _printDocument = printDocument;
        if (existingDocument is not null
            && (existingDocument.Type != documentType || existingDocument.IsValidated))
        {
            throw new ArgumentException("Le document à modifier doit être un brouillon du type choisi.", nameof(existingDocument));
        }
        var documentLabel = GetDocumentLabel(documentType);
        Text = cashSale ? "Vente comptant" : documentType switch
        {
            _ when existingDocument is not null => $"Modifier {documentLabel}",
            CommercialDocumentType.Invoice => "Nouvelle facture",
            CommercialDocumentType.CreditNote => "Nouvel avoir",
            _ => $"Nouveau {documentLabel}"
        };
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1280, 760);
        MinimumSize = new Size(1000, 620);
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
                e.Value = ClientDisplay(client);
            }
        };
        _client.DataSource = _clients;
        ConfigureSearchableCombo(
            _client,
            _clients,
            client => $"{client.Code} {client.Name}",
            refreshItems: () =>
            {
                _clients.Clear();
                _clients.AddRange(clientRepository.Search(string.Empty));
                if (existingDocument is not null
                    && !_clients.Any(client => string.Equals(
                        client.Code, existingDocument.Client.Code, StringComparison.OrdinalIgnoreCase)))
                {
                    _clients.Add(existingDocument.Client);
                }
            });
        _client.SelectionChangeCommitted += (_, _) => SetArticlePrice();
        clientRow.Controls.Add(_client);
        if (cashSale)
        {
            _client.Visible = false;
            clientRow.Controls.Add(MakeLabel("NOM"));
            _cashName.Width = 220;
            ConfigureTextBox(_cashName);
            clientRow.Controls.Add(_cashName);
            clientRow.Controls.Add(MakeLabel("ADRESSE"));
            _cashAddress.Width = 300;
            ConfigureTextBox(_cashAddress);
            clientRow.Controls.Add(_cashAddress);
        }
        clientRow.Controls.Add(MakeLabel("    DATE"));
        var date = new DateTimePicker { Width = 150, Format = DateTimePickerFormat.Short };
        if (existingDocument is not null)
        {
            _client.Enabled = !invoiceHasDeliveryNotes;
            date.Value = existingDocument.Date;
            Shown += (_, _) => _client.SelectedIndex = existingClientIndex;
        }
        clientRow.Controls.Add(date);
        if (existingDocument?.Type == CommercialDocumentType.Invoice)
        {
            clientRow.Controls.Add(MakeLabel("TYPE FACTURE"));
            ConfigureCombo(_invoiceCategory, 230);
            _invoiceCategory.DropDownStyle = ComboBoxStyle.DropDownList;
            _invoiceCategory.Items.AddRange(["Facture brouillon", "Facture issue des BL"]);
            _invoiceCategory.SelectedIndex = existingDocument.IsInvoiceFromDeliveryNotes ? 1 : 0;
            clientRow.Controls.Add(_invoiceCategory);
        }
        layout.Controls.Add(clientRow, 0, 0);

        var entryRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false, AutoScroll = true };
        entryRow.Controls.Add(MakeLabel("CODE"));
        ConfigureCombo(_article, 160);
        var articles = articleRepository.Search(string.Empty);
        foreach (var article in articles)
        {
            _articles.Add(article);
        }
        _article.DisplayMember = nameof(Article.Code);
        _article.DataSource = _articles;
        ConfigureSearchableCombo(_article, _articles, article => article.Code,
            captureSearch: text => _articleSearchText = text);
        _article.DropDownHeight = 480;
        _ = new ComboBoxDropDownHover(_article, index =>
        {
            if (index >= 0 && index < _article.Items.Count && _article.Items[index] is Article hovered)
                _articleDescription.Text = hovered.Designation;
        });
        _article.SelectedIndexChanged += (_, _) =>
        {
            if (_article.DroppedDown && _article.Focused)
            {
                _article.BeginInvoke(() =>
                {
                    if (!_article.IsDisposed && _article.DroppedDown && _article.Focused
                        && _article.SelectedItem is Article selected)
                        _articleDescription.Text = selected.Designation;
                });
            }
        };
        _article.DropDownClosed += (_, _) =>
        {
            _article.BeginInvoke(() =>
            {
                if (!_article.IsDisposed && !_article.DroppedDown && !_searchingArticleDescription)
                {
                    _articleDescription.Text = _article.SelectedItem is Article selected
                        && string.Equals(_article.Text, selected.Code, StringComparison.OrdinalIgnoreCase)
                        ? selected.Designation : string.Empty;
                }
            });
        };
        _article.SelectionChangeCommitted += (_, _) =>
        {
            _searchingArticleDescription = false;
            _articleSearchText = null;
            _manualArticle = null;
            if (_article.SelectedItem is Article selected)
                _articleDescription.Text = selected.Designation;
            SetArticlePrice();
        };
        _article.TextUpdate += (_, _) =>
        {
            _searchingArticleDescription = false;
            _articleDescription.SelectedIndex = -1;
            _articleDescription.Text = string.Empty;
            if (_manualArticle is not null
                && !string.Equals(_article.Text, _manualArticle.Designation, StringComparison.Ordinal))
            {
                _manualArticle = null;
            }
        };
        entryRow.Controls.Add(_article);
        entryRow.Controls.Add(MakeLabel(" LIBELLÉ"));
        ConfigureCombo(_articleDescription, 220);
        _articleDescription.DisplayMember = nameof(Article.Designation);
        _articleDescription.DataSource = _articles.ToList();
        ConfigureSearchableCombo(_articleDescription, _articles, article => article.Designation,
            captureSearch: text => _articleSearchText = text);
        _articleDescription.SelectionChangeCommitted += (_, _) =>
        {
            if (_articleDescription.SelectedItem is Article selected)
            {
                SelectCatalogArticle(selected);
                _searchingArticleDescription = false;
                _articleSearchText = null;
                _manualArticle = null;
                SetArticlePrice();
            }
        };
        _articleDescription.TextUpdate += (_, _) =>
        {
            _searchingArticleDescription = true;
            _article.SelectedIndex = -1;
            _article.Text = string.Empty;
            _manualArticle = null;
        };
        entryRow.Controls.Add(_articleDescription);
        entryRow.Controls.Add(MakeLabel(" TARIF"));
        _priceSelection.Width = Math.Max(190, TextRenderer.MeasureText("0 - Saisie libre", Font).Width + 30);
        _priceSelection.Height = 30;
        _priceSelection.BackColor = Color.FromArgb(13, 24, 18);
        _priceSelection.ForeColor = ForeColor;
        _priceSelection.FlatStyle = FlatStyle.Flat;
        _priceSelection.Click += (_, _) =>
        {
            var selected = ChooseTariff(this, _tariffs, _selectedTariffIndex);
            if (selected is int index)
                SelectArticleTariff(index);
        };
        entryRow.Controls.Add(_priceSelection);
        entryRow.Controls.Add(MakeLabel(" TVA"));
        ConfigureCombo(_vatRateSelection, 115);
        _vatRateSelection.Items.Add(new VatRateOption(string.Empty, null));
        foreach (var vatRate in (vatRateRepository ?? new VatRateRepository()).GetAll())
        {
            _vatRateSelection.Items.Add(new VatRateOption($"{vatRate.Rate:0.##} %", vatRate.Rate));
        }
        _vatRateSelection.SelectedIndex = _vatRateSelection.Items.Count > 1 ? 1 : 0;
        entryRow.Controls.Add(_vatRateSelection);
        entryRow.Controls.Add(MakeLabel(" QTE"));
        _quantity.Width = 70;
        ConfigureTextBox(_quantity);
        _quantity.Enter += (_, _) => _quantity.SelectAll();
        entryRow.Controls.Add(_quantity);
        entryRow.Controls.Add(MakeLabel(" PRIX TTC"));
        _ttcPrice.Width = 100;
        ConfigureTextBox(_ttcPrice);
        _ttcPrice.Enter += (_, _) => _ttcPrice.SelectAll();
        _ttcPrice.TextChanged += (_, _) =>
        {
            MarkArticlePriceAsFreeEntry();
            UpdateHtFromTtc();
        };
        entryRow.Controls.Add(_ttcPrice);
        entryRow.Controls.Add(MakeLabel(" PRIX HT"));
        _unitPrice.Width = 100;
        ConfigureTextBox(_unitPrice);
        _unitPrice.Enter += (_, _) => _unitPrice.SelectAll();
        _unitPrice.Text = string.Empty;
        entryRow.Controls.Add(_unitPrice);
        _unitPrice.TextChanged += (_, _) =>
        {
            MarkArticlePriceAsFreeEntry();
            UpdateTtcFromHt();
        };
        _vatRateSelection.SelectedValueChanged += (_, _) => UpdatePricesForVatChange();
        layout.Controls.Add(entryRow, 0, 1);
        SetArticlePrice();
        Shown += (_, _) =>
        {
            _article.SelectedIndex = -1;
            _article.Text = string.Empty;
            _articleDescription.SelectedIndex = -1;
            _articleDescription.Text = string.Empty;
            SetArticlePrice();
        };

        ConfigureGrid();
        _lines.ListChanged += (_, _) => { UpdateTotalHt(); RefreshLineGrid(); };
        _linesGrid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0 && _linesGrid.Rows[e.RowIndex].Tag is string number)
                EditDeliveryNumber(number);
        };
        _linesGrid.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Delete)
            {
                return;
            }

            e.Handled = true;
            e.SuppressKeyPress = true;
            RemoveLine();
        };
        if (existingDocument is not null)
        {
            foreach (var line in existingDocument.Lines)
            {
                _lines.Add(line);
            }
        }
        layout.Controls.Add(_linesGrid, 0, 2);
        ApplicationDisplay.Apply(this, _client, _article, _articleDescription, _linesGrid);
        layout.RowStyles[0].Height = Math.Max(layout.RowStyles[0].Height, _client.Height + 12);
        layout.RowStyles[1].Height = Math.Max(layout.RowStyles[1].Height,
            _article.Height + SystemInformation.HorizontalScrollBarHeight + 12);

        var actionLayout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2
        };
        actionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        actionLayout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        var utilityActions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            WrapContents = false,
            FlowDirection = FlowDirection.RightToLeft
        };
        _totalHtLabel.AutoSize = true;
        _totalHtLabel.Font = new Font(Font, FontStyle.Bold);
        _totalHtLabel.Padding = new Padding(12, 8, 8, 0);
        utilityActions.Controls.Add(_totalHtLabel);
        var print = MakeButton("[APERÇU / PDF / IMPRIMER] Brouillon");
        print.Click += (_, _) => PrintCurrentDraft(date.Value);
        utilityActions.Controls.Add(print);
        utilityActions.Controls.Add(MakeLabel("Recherchez par code ou libellé, ou saisissez une désignation libre."));
        actionLayout.Controls.Add(utilityActions, 0, 0);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false
        };
        var save = MakeButton(cashSale ? "[ENTREE] Valider et supprimer" : $"[ENTREE] Enregistrer {GetSaveLabel(documentType)}");
        save.Click += (_, _) => Save(date.Value);
        var cancel = MakeButton("[ESC] Annuler");
        cancel.Click += (_, _) => Close();
        var addLine = MakeButton("[+] Ajouter ligne");
        addLine.Click += (_, _) => AddLine();
        var insertLine = MakeButton("[INS] Insérer avant");
        insertLine.Click += (_, _) => InsertLine();
        var editLine = MakeButton("[MOD] Modifier ligne");
        editLine.Click += (_, _) => EditSelectedLine();
        var remove = MakeButton("[-] Retirer ligne");
        remove.Click += (_, _) => RemoveLine();
        actions.Controls.Add(save);
        actions.Controls.Add(cancel);
        actions.Controls.Add(addLine);
        actions.Controls.Add(insertLine);
        actions.Controls.Add(editLine);
        actions.Controls.Add(remove);
        actionLayout.Controls.Add(actions, 0, 1);
        layout.Controls.Add(actionLayout, 0, 3);
        AcceptButton = save;
        FormClosing += (_, e) =>
        {
            if (e.CloseReason != CloseReason.UserClosing || _closingAfterSave)
            {
                return;
            }

            if (_cashSale || (_lines.Count == 0 && !HasPendingArticle()))
            {
                DialogResult = DialogResult.Cancel;
                return;
            }
            var answer = MessageBox.Show(this,
                "Voulez-vous enregistrer ce brouillon avant de fermer ?",
                "Enregistrer le brouillon", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
            if (answer == DialogResult.Cancel)
            {
                e.Cancel = true;
                return;
            }
            if (answer == DialogResult.No)
            {
                DialogResult = DialogResult.Cancel;
                return;
            }
            if (HasPendingArticle() && !AddLine(insertBeforeSelected: false))
            {
                e.Cancel = true;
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

        if (clients.Count == 0 && !cashSale)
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
        AddColumn("Quantité", nameof(CommercialDocumentLine.Quantity), 100,
            DocumentQuantityFormat.Pattern, DocumentQuantityFormat.Culture);
        AddColumn("Prix unitaire HT", nameof(CommercialDocumentLine.UnitPriceHt), 150, "N2");
        AddColumn("TVA %", nameof(CommercialDocumentLine.VatRate), 90, "N2");
        AddColumn("Total HT", nameof(CommercialDocumentLine.TotalHt), 150, "N2");
    }

    private void RefreshLineGrid()
    {
        var selected = _linesGrid.CurrentRow?.Tag as CommercialDocumentLine;
        _linesGrid.Rows.Clear();
        string? previous = null;
        var hasDeliveryGroups = _lines.Any(line => line.DeliveryNoteNumber.Length > 0);
        foreach (var line in _lines)
        {
            if (hasDeliveryGroups && line.DeliveryNoteNumber != previous)
            {
                var heading = line.DeliveryNoteNumber.Length == 0
                    ? "Lignes sans BL identifié"
                    : $"BL : {line.DeliveryNoteNumber}";
                var header = _linesGrid.Rows[_linesGrid.Rows.Add("", heading)];
                if (line.DeliveryNoteNumber.Length > 0)
                    header.Tag = line.DeliveryNoteNumber;
                header.DefaultCellStyle.BackColor = Color.FromArgb(0, 65, 75);
                header.DefaultCellStyle.ForeColor = Color.White;
                previous = line.DeliveryNoteNumber;
            }
            var row = _linesGrid.Rows[_linesGrid.Rows.Add()];
            row.SetValues(line.ArticleCode, line.Designation, line.Quantity ?? (object)DBNull.Value,
                line.UnitPriceHt ?? (object)DBNull.Value, line.VatRate ?? (object)DBNull.Value,
                line.TotalHt ?? (object)DBNull.Value);
            row.Tag = line;
            if (ReferenceEquals(selected, line))
                _linesGrid.CurrentCell = row.Cells[0];
        }
    }

    private void EditDeliveryNumber(string currentNumber)
    {
        using var form = new Form
        {
            Text = "Modifier le numéro du BL",
            StartPosition = FormStartPosition.CenterParent,
            Size = new Size(480, 170),
            MinimumSize = new Size(400, 150),
            BackColor = BackColor,
            ForeColor = ForeColor,
            Font = Font
        };
        var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(12) };
        var input = new TextBox { Text = currentNumber, Width = 260, MaxLength = 100 };
        ConfigureTextBox(input);
        var save = MakeButton("Enregistrer");
        save.Click += (_, _) =>
        {
            var number = input.Text.Trim();
            if (number.Length == 0 || _lines.Any(line => line.DeliveryNoteNumber == number && number != currentNumber)
                || _existingDocument!.DeliveryNoteNumbers.Any(existing =>
                    existing != currentNumber && !_deliveryNumberChanges.ContainsKey(existing) && existing == number))
            {
                MessageBox.Show(form, "Saisissez un numéro non vide qui n'est pas déjà utilisé dans cette facture.",
                    "Numéro de BL invalide", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (number != currentNumber)
            {
                var original = _deliveryNumberChanges.FirstOrDefault(change => change.Value == currentNumber).Key
                    ?? currentNumber;
                if (number == original)
                    _deliveryNumberChanges.Remove(original);
                else
                    _deliveryNumberChanges[original] = number;
                foreach (var line in _lines.Where(line => line.DeliveryNoteNumber == currentNumber))
                    line.DeliveryNoteNumber = number;
                RefreshLineGrid();
            }
            form.DialogResult = DialogResult.OK;
            form.Close();
        };
        layout.Controls.Add(MakeLabel("Numéro sur le BL papier"));
        layout.Controls.Add(input);
        layout.Controls.Add(save);
        form.Controls.Add(layout);
        form.AcceptButton = save;
        form.ShowDialog(this);
    }

    private void AddColumn(string title, string property, int width, string? format = null, IFormatProvider? formatProvider = null)
    {
        _linesGrid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = title,
            DataPropertyName = property,
            Width = width,
            SortMode = DataGridViewColumnSortMode.NotSortable,
            DefaultCellStyle = format is null
                ? new DataGridViewCellStyle()
                : new DataGridViewCellStyle { Format = format, FormatProvider = formatProvider }
        });
    }

    private void AddLine() => AddLine(insertBeforeSelected: false);

    private void InsertLine() => AddLine(insertBeforeSelected: true);

    private bool AddLine(bool insertBeforeSelected)
    {
        var article = ResolveArticle(out var ambiguous);
        if (article is null && !ambiguous)
        {
            article = CreateUncataloguedLineArticle(PendingArticleText());
        }
        if (article is null)
        {
            MessageBox.Show(this, ambiguous
                    ? "Plusieurs articles correspondent à cette recherche. Choisissez l'article souhaité dans la liste."
                    : "Sélectionnez un article du catalogue ou saisissez une désignation libre.",
                "Article requis", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _article.Focus();
            return false;
        }

        var isDateLine = IsDateDesignation(article.Designation);
        if (!isDateLine && string.IsNullOrWhiteSpace(_quantity.Text))
        {
            if (_quantityWarningAcknowledgedLine is not { } acknowledgedLine
                || acknowledgedLine.Code != article.Code
                || acknowledgedLine.Designation != article.Designation)
            {
                _quantityWarningAcknowledgedLine = (article.Code, article.Designation);
                ShowMissingQuantityWarning(this);
                _quantity.Focus();
                return false;
            }
        }
        decimal? quantity = null;
        if (!isDateLine && !string.IsNullOrWhiteSpace(_quantity.Text))
        {
            if (!DecimalInput.TryParse(_quantity, out var enteredQuantity))
            {
                MessageBox.Show(this, "La quantité saisie est invalide.",
                    "Quantité invalide", MessageBoxButtons.OK, MessageBoxIcon.Information);
                _quantity.Focus();
                return false;
            }
            quantity = enteredQuantity;
        }
        if (quantity is decimal quantityValue
            && (quantityValue == 0
                || Math.Abs(quantityValue) > 999999999
                || quantityValue != decimal.Round(quantityValue, 3, MidpointRounding.ToZero)))
        {
            MessageBox.Show(this, "La quantité doit être non nulle et comporter au maximum trois décimales.",
                "Quantité invalide", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _quantity.Focus();
            return false;
        }
        if (!isDateLine && !string.IsNullOrWhiteSpace(_ttcPrice.Text)
            && (!DecimalInput.TryParse(_ttcPrice, out var enteredTtc) || enteredTtc < 0))
        {
            MessageBox.Show(this, "Le prix TTC doit être un montant positif ou nul.",
                "Prix TTC invalide", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _ttcPrice.Focus();
            return false;
        }
        decimal? unitPrice = isDateLine ? null : string.IsNullOrWhiteSpace(_unitPrice.Text)
            ? 0 : DecimalInput.TryParse(_unitPrice, out var enteredUnitPrice) ? enteredUnitPrice : -1;
        if (unitPrice is < 0)
        {
            MessageBox.Show(this, "Le prix doit être un montant positif ou nul. La virgule et le point sont acceptés.",
                "Prix invalide", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _unitPrice.Focus();
            return false;
        }
        var vatRate = (_vatRateSelection.SelectedItem as VatRateOption)?.Rate;
        if (!isDateLine && vatRate is null)
        {
            MessageBox.Show(this, "Sélectionnez un taux de TVA.", "TVA requise",
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            _vatRateSelection.Focus();
            return false;
        }

        var line = new CommercialDocumentLine
        {
            ArticleCode = article.Code,
            FamilyCode = article.FamilyCode,
            Designation = article.Designation,
            Quantity = quantity,
            UnitPriceHt = unitPrice,
            VatRate = isDateLine ? null : vatRate
        };
        var selectedLine = _linesGrid.CurrentRow?.Tag as CommercialDocumentLine;
        var insertionIndex = insertBeforeSelected && selectedLine is not null
            ? _lines.IndexOf(selectedLine)
            : _lines.Count;
        if (insertBeforeSelected && selectedLine is not null)
            line.DeliveryNoteNumber = selectedLine.DeliveryNoteNumber;
        if (insertionIndex < 0)
        {
            insertionIndex = _lines.Count;
        }
        _lines.Insert(insertionIndex, line);
        _quantityWarningAcknowledgedLine = null;
        var addedRow = _linesGrid.Rows.Cast<DataGridViewRow>().First(row => ReferenceEquals(row.Tag, line));
        _linesGrid.CurrentCell = addedRow.Cells[0];

        _manualArticle = null;
        _article.DataSource = _articles.ToList();
        _article.SelectedIndex = -1;
        _article.Text = string.Empty;
        _articleDescription.SelectedIndex = -1;
        _articleDescription.Text = string.Empty;
        _searchingArticleDescription = false;
        _articleSearchText = null;
        SelectArticleTariff(0);
        _ttcPrice.Clear();
        _unitPrice.Clear();
        _quantity.Clear();
        _ttcPriceIsSource = false;
        _article.Focus();
        return true;
    }

    private void ShowMissingQuantityWarning(IWin32Window owner)
    {
        MessageBox.Show(owner,
            "La quantité n'est pas renseignée. Saisissez-la, ou validez de nouveau pour continuer sans quantité.",
            "Quantité non renseignée", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    private void EditSelectedLine()
    {
        if (_linesGrid.CurrentRow?.Tag is not CommercialDocumentLine line)
        {
            MessageBox.Show(this, "Sélectionnez une ligne à modifier.",
                "Aucune ligne sélectionnée", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var form = new Form
        {
            Text = "Modifier la ligne",
            StartPosition = FormStartPosition.CenterParent,
            Size = new Size(620, 360),
            MinimumSize = new Size(540, 270),
            BackColor = BackColor,
            ForeColor = ForeColor,
            Font = Font
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 5,
            Padding = new Padding(16)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var index = 0; index < 4; index++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        }
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        form.Controls.Add(layout);

        var designation = new TextBox { Text = line.Designation, MaxLength = 200, Dock = DockStyle.Fill };
        var quantity = new TextBox
        {
            Text = DocumentQuantityFormat.Format(line.Quantity),
            Width = 160
        };
        var price = new TextBox
        {
            Text = line.UnitPriceHt is decimal unitPrice ? DecimalInput.Format(unitPrice) : string.Empty,
            Width = 160
        };
        foreach (var input in new[] { designation, quantity, price })
        {
            ConfigureTextBox(input);
        }
        AddEditorField(layout, 0, "Désignation", designation);
        AddEditorField(layout, 1, "Quantité", quantity);
        AddEditorField(layout, 2, "Prix unitaire HT", price);
        var tariff = MakeButton("Prix actuel / saisie libre");
        tariff.Width = 260;
        var selectedTariff = 0;
        var applyingTariff = false;
        var tariffs = new List<TariffOption> { new("Prix actuel / saisie libre", null) };
        var catalogArticle = _articles.FirstOrDefault(article =>
            string.Equals(article.Code, line.ArticleCode, StringComparison.OrdinalIgnoreCase));
        if (catalogArticle is not null)
        {
            var prices = new[] { catalogArticle.Price0, catalogArticle.Price1, catalogArticle.Price2,
                catalogArticle.Price3, catalogArticle.Price4, catalogArticle.Price5 };
            for (var index = 0; index < prices.Length; index++)
                tariffs.Add(new TariffOption($"Tarif {index + 1}", prices[index]));
        }
        tariff.Click += (_, _) =>
        {
            var selected = ChooseTariff(form, tariffs, selectedTariff);
            if (selected is int index)
            {
                selectedTariff = index;
                tariff.Text = TariffLabel(tariffs, index);
                applyingTariff = true;
                try
                {
                    if (tariffs[index].Price is decimal value)
                        price.Text = DecimalInput.Format(value);
                }
                finally
                {
                    applyingTariff = false;
                }
            }
        };
        price.TextChanged += (_, _) =>
        {
            if (!applyingTariff)
            {
                selectedTariff = 0;
                tariff.Text = TariffLabel(tariffs, 0);
            }
        };
        AddEditorField(layout, 3, "Tarif", tariff);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft
        };
        var save = MakeButton("[ENTREE] Enregistrer");
        var quantityWarningAcknowledged = false;
        save.Click += (_, _) =>
        {
            var isDateLine = IsDateDesignation(designation.Text);
            if (!isDateLine && string.IsNullOrWhiteSpace(quantity.Text))
            {
                if (!quantityWarningAcknowledged)
                {
                    quantityWarningAcknowledged = true;
                    ShowMissingQuantityWarning(form);
                    quantity.Focus();
                    return;
                }
            }
            var hasQuantity = !isDateLine && !string.IsNullOrWhiteSpace(quantity.Text);
            var parsedQuantity = 0m;
            var quantityValid = !hasQuantity || DecimalInput.TryParse(quantity, out parsedQuantity);
            decimal? newQuantity = hasQuantity ? parsedQuantity : null;
            decimal? newPrice = isDateLine ? null : string.IsNullOrWhiteSpace(price.Text)
                ? 0 : DecimalInput.TryParse(price, out var parsedPrice) ? parsedPrice : -1;
            if (string.IsNullOrWhiteSpace(designation.Text) || !quantityValid
                || newQuantity is decimal quantityValue
                    && (quantityValue == 0
                        || Math.Abs(quantityValue) > 999999999
                        || quantityValue != decimal.Round(quantityValue, 3, MidpointRounding.ToZero))
                || newPrice is < 0)
            {
                MessageBox.Show(form, "Vérifiez la désignation, la quantité (3 décimales maximum) et le prix HT.",
                    "Valeurs invalides", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            line.Designation = designation.Text.Trim();
            line.Quantity = newQuantity;
            line.UnitPriceHt = newPrice;
            if (isDateLine)
            {
                line.VatRate = null;
            }
            _lines.ResetBindings();
            form.DialogResult = DialogResult.OK;
            form.Close();
        };
        var cancel = MakeButton("[ESC] Annuler");
        cancel.Click += (_, _) => { form.DialogResult = DialogResult.Cancel; form.Close(); };
        actions.Controls.Add(save);
        actions.Controls.Add(cancel);
        layout.Controls.Add(actions, 0, 4);
        layout.SetColumnSpan(actions, 2);
        form.AcceptButton = save;
        form.CancelButton = cancel;
        form.ShowDialog(this);
    }

    private void AddEditorField(TableLayoutPanel layout, int row, string label, Control field)
    {
        layout.Controls.Add(MakeLabel(label), 0, row);
        layout.Controls.Add(field, 1, row);
    }

    private void RemoveLine()
    {
        if (_linesGrid.CurrentRow?.Tag is CommercialDocumentLine line)
        {
            _lines.Remove(line);
        }
    }

    private void SetArticlePrice()
    {
        var article = _manualArticle ?? _article.SelectedItem as Article;
        var hasCatalogReference = article is not null && !string.IsNullOrWhiteSpace(article.Code);
        _tariffs.Clear();
        _tariffs.Add(new TariffOption("0 - Saisie libre", null));
        if (article is not null && hasCatalogReference)
        {
            var prices = new[]
            {
                article.Price0, article.Price1, article.Price2,
                article.Price3, article.Price4, article.Price5
            };
            for (var index = 0; index < prices.Length; index++)
            {
                _tariffs.Add(new TariffOption($"Tarif {index + 1}", prices[index]));
            }
        }
        _ttcPriceIsSource = false;
        _ttcPrice.Clear();
        _unitPrice.Clear();
        SelectArticleTariff(hasCatalogReference ? GetDefaultTariffIndex() : 0);
    }

    private int GetDefaultTariffIndex()
    {
        if (_cashSale)
            return 2;

        return _client.SelectedItem is Client client
            ? client.Category switch
            {
                ClientCategory.Artisan => 1,
                ClientCategory.Particulier => 2,
                _ => 0
            }
            : 0;
    }

    private void UpdatePricesForVatChange()
    {
        if (_ttcPriceIsSource)
        {
            UpdateHtFromTtc();
            return;
        }

        UpdateTtcFromHt();
    }

    private void UpdateHtFromTtc()
    {
        if (_updatingPrices)
        {
            return;
        }

        _ttcPriceIsSource = !string.IsNullOrWhiteSpace(_ttcPrice.Text);
        if (!_ttcPriceIsSource
            || !DecimalInput.TryParse(_ttcPrice, out var ttc)
            || _vatRateSelection.SelectedItem is not VatRateOption vatRate)
        {
            SetPriceText(_unitPrice, string.Empty);
            return;
        }

        var unitPrice = decimal.Round(ttc / (1 + (vatRate.Rate ?? 0) / 100),
            2, MidpointRounding.AwayFromZero);
        SetPriceText(_unitPrice, DecimalInput.Format(unitPrice));
    }

    private void UpdateTtcFromHt()
    {
        if (_updatingPrices)
        {
            return;
        }

        _ttcPriceIsSource = false;
        if (string.IsNullOrWhiteSpace(_unitPrice.Text)
            || !DecimalInput.TryParse(_unitPrice, out var unitPrice)
            || _vatRateSelection.SelectedItem is not VatRateOption { Rate: decimal rate })
        {
            SetPriceText(_ttcPrice, string.Empty);
            return;
        }

        var ttc = decimal.Round(unitPrice * (1 + rate / 100), 2, MidpointRounding.AwayFromZero);
        SetPriceText(_ttcPrice, DecimalInput.Format(ttc));
    }

    private void SetPriceText(TextBox textBox, string text)
    {
        _updatingPrices = true;
        textBox.Text = text;
        _updatingPrices = false;
    }

    private void UpdateTotalHt()
    {
        _totalHtLabel.Text = !_lines.Any(line => line.TotalHt.HasValue)
            ? "TOTAL HT :"
            : $"TOTAL HT : {_lines.Sum(line => line.TotalHt ?? 0).ToString("N2", CultureInfo.GetCultureInfo("fr-FR"))} €";
    }

    private static bool IsDateDesignation(string designation)
    {
        var parts = designation.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length == 0)
            return false;

        if (DateOnly.TryParseExact(parts[0],
                ["d/M/yyyy", "d/M/yy", "d-M-yyyy", "d-M-yy", "d.M.yyyy", "d.M.yy",
                 "yyyy-M-d", "yyyy/M/d", "yyyy.M.d"],
                CultureInfo.InvariantCulture, DateTimeStyles.None, out _))
            return true;

        if (parts.Length < 3)
            return false;
        var day = string.Equals(parts[0], "1er", StringComparison.OrdinalIgnoreCase) ? "1" : parts[0];
        var date = $"{day} {parts[1]} {parts[2]}";
        var french = CultureInfo.GetCultureInfo("fr-FR");
        if (DateOnly.TryParseExact(date,
                ["d MMMM yyyy", "d MMM yyyy", "d MMMM yy", "d MMM yy", "d M yyyy", "d M yy"],
                french, DateTimeStyles.None, out _))
            return true;

        if (parts.Length < 4)
            return false;
        day = string.Equals(parts[1], "1er", StringComparison.OrdinalIgnoreCase) ? "1" : parts[1];
        date = $"{parts[0]} {day} {parts[2]} {parts[3]}";
        return DateOnly.TryParseExact(date, ["dddd d MMMM yyyy", "dddd d MMM yyyy", "dddd d MMMM yy", "dddd d MMM yy"],
            french, DateTimeStyles.None, out _);
    }

    private Article? ResolveArticle(out bool ambiguous)
    {
        ambiguous = false;
        var entered = PendingArticleText().Trim();
        if (entered.Length == 0)
            return null;
        if (_manualArticle is not null
            && string.Equals(entered, _manualArticle.Designation, StringComparison.OrdinalIgnoreCase))
        {
            return _manualArticle;
        }
        if (_searchingArticleDescription)
        {
            var matches = _articles.Where(article =>
                string.Equals(entered, article.Designation, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
            if (matches.Count == 1)
            {
                SelectCatalogArticle(matches[0]);
                return matches[0];
            }
            if (matches.Count > 1)
            {
                ambiguous = true;
                _articleDescription.DroppedDown = true;
            }
            return null;
        }

        var exactCode = _articles.FirstOrDefault(article =>
            string.Equals(entered, article.Code, StringComparison.OrdinalIgnoreCase));
        if (exactCode is not null)
        {
            SelectCatalogArticle(exactCode);
            return exactCode;
        }
        var exactDesignationMatches = _articles.Where(article =>
            string.Equals(entered, article.Designation, StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
        if (exactDesignationMatches.Count == 1)
        {
            SelectCatalogArticle(exactDesignationMatches[0]);
            return exactDesignationMatches[0];
        }
        if (exactDesignationMatches.Count > 1)
        {
            ambiguous = true;
            _article.DroppedDown = true;
            return null;
        }
        return null;
    }

    private void SelectCatalogArticle(Article article)
    {
        _articleSearchText = null;
        _article.DataSource = _articles.ToList();
        _article.SelectedItem = article;
        _articleDescription.Text = article.Designation;
        _searchingArticleDescription = false;
    }

    private string PendingArticleText() =>
        _articleSearchText ?? (_searchingArticleDescription ? _articleDescription.Text : _article.Text);

    private bool HasPendingArticle() => !string.IsNullOrWhiteSpace(PendingArticleText());

    private Article? CreateUncataloguedLineArticle(string entered)
    {
        var designation = entered.Trim();
        if (designation.Length == 0)
        {
            return null;
        }

        _manualArticle = new Article
        {
            Designation = designation
        };
        var ttcPriceIsSource = _ttcPriceIsSource;
        var ttcPriceText = _ttcPrice.Text;
        var unitPriceText = _unitPrice.Text;
        SetArticlePrice();
        if (ttcPriceIsSource)
        {
            _ttcPrice.Text = ttcPriceText;
        }
        else
        {
            _unitPrice.Text = unitPriceText;
        }
        _article.SelectedIndex = -1;
        _article.Text = string.Empty;
        _articleDescription.Text = designation;
        _searchingArticleDescription = true;
        _articleSearchText = designation;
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
                || string.Equals(entered, ClientDisplay(selected), StringComparison.OrdinalIgnoreCase)))
        {
            return selected;
        }

        var exactEntered = _clients.FirstOrDefault(client =>
            string.Equals(client.Code, entered, StringComparison.OrdinalIgnoreCase));
        if (exactEntered is not null)
        {
            _client.SelectedItem = exactEntered;
            return exactEntered;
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

    private static string ClientDisplay(Client client) => string.IsNullOrWhiteSpace(client.Name)
        ? client.Code
        : $"{client.Code} - {client.Name}";

    private void PrintCurrentDraft(DateTime date)
    {
        if (_printDocument is null)
        {
            MessageBox.Show(this, "L'impression n'est pas disponible dans cette fenêtre.",
                "Impression indisponible", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (HasPendingArticle() && !AddLine(insertBeforeSelected: false))
        {
            return;
        }
        if (!TryBuildDocument(date, out var document))
        {
            return;
        }

        if (_existingDocument is null && !_cashSale)
        {
            _previewDraftNumber ??= CommercialDocumentTitleFormatter.CreatePreviewDraftNumber(_documentType);
            document.Number = _previewDraftNumber;
        }
        try
        {
            _printDocument(document, this);
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, $"Impossible d'imprimer le brouillon.\n{exception.Message}",
                "Erreur d'impression", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void Save(DateTime date)
    {
        if (HasPendingArticle() && !AddLine(insertBeforeSelected: false))
        {
            return;
        }
        if (!TryBuildDocument(date, out var document))
        {
            return;
        }

        if (_cashSale)
        {
            try
            {
                _completeCashSale!(document);
            }
            catch (Exception exception)
            {
                MessageBox.Show(this, $"Impossible de valider la vente comptant.\n{exception.Message}",
                    "Erreur de validation", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }
        }
        Document = document;
        _closingAfterSave = true;
        DialogResult = DialogResult.OK;
        Close();
    }

    private bool TryBuildDocument(DateTime date, out CommercialDocument document)
    {
        var client = _cashSale
            ? new Client { Code = "COMPTANT", Name = _cashName.Text.Trim(), Address = _cashAddress.Text.Trim() }
            : ResolveClient();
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
            IsCashSale = _cashSale,
            Date = date.Date,
            Client = client,
            Number = _existingDocument?.Number ?? _previewDraftNumber ?? string.Empty,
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
        combo.FormattingEnabled = true;
        combo.DropDownStyle = ComboBoxStyle.DropDownList;
        combo.AutoCompleteMode = AutoCompleteMode.None;
        combo.AutoCompleteSource = AutoCompleteSource.ListItems;
        combo.BackColor = Color.FromArgb(13, 24, 18);
        combo.ForeColor = ForeColor;
        combo.FlatStyle = FlatStyle.Flat;
    }

    private static void ConfigureSearchableCombo<T>(
        ComboBox combo,
        IReadOnlyList<T> items,
        Func<T, string> searchableText,
        Action? refreshItems = null,
        Action<string>? captureSearch = null)
    {
        combo.DropDownStyle = ComboBoxStyle.DropDown;
        combo.AutoCompleteMode = AutoCompleteMode.None;
        combo.AutoCompleteSource = AutoCompleteSource.None;
        combo.SelectedIndex = -1;
        combo.Text = string.Empty;
        var searchVersion = 0;
        var committedSelection = false;
        combo.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Delete)
            {
                return;
            }

            e.Handled = true;
            e.SuppressKeyPress = true;
            searchVersion++;
            committedSelection = false;
            captureSearch?.Invoke(string.Empty);
            combo.DataSource = items.ToList();
            combo.SelectedIndex = -1;
            combo.Text = string.Empty;
            combo.SelectionStart = 0;
            combo.DroppedDown = true;
        };
        combo.SelectionChangeCommitted += (_, _) =>
        {
            committedSelection = true;
            searchVersion++;
        };
        combo.TextUpdate += (_, _) =>
        {
            var search = combo.Text;
            captureSearch?.Invoke(search);
            var currentVersion = ++searchVersion;
            committedSelection = false;
            var selectionStart = combo.SelectionStart;
            var matchingItems = string.IsNullOrWhiteSpace(search)
                ? items
                : items.Where(item => searchableText(item).Contains(
                    search.Trim(), StringComparison.CurrentCultureIgnoreCase)).ToList();

            if (matchingItems.Count == 0 && combo.DroppedDown)
                combo.DroppedDown = false;
            combo.DataSource = matchingItems.ToList();
            combo.SelectedIndex = -1;
            combo.Text = search;
            combo.SelectionStart = Math.Min(selectionStart, combo.Text.Length);
            combo.SelectionLength = 0;
            if (matchingItems.Count > 0 && !combo.DroppedDown)
            {
                combo.DroppedDown = true;
            }

            combo.BeginInvoke(() =>
            {
                if (combo.IsDisposed || currentVersion != searchVersion || committedSelection
                    || captureSearch is not null && !combo.ContainsFocus)
                {
                    return;
                }

                combo.SelectedIndex = -1;
                combo.Text = search;
                combo.SelectionStart = Math.Min(selectionStart, combo.Text.Length);
                combo.SelectionLength = 0;
            });
        };
        combo.MouseDown += (_, e) =>
        {
            if (e.Button != MouseButtons.Left)
            {
                return;
            }

            combo.BeginInvoke(() =>
            {
                if (combo.IsDisposed)
                {
                    return;
                }

                refreshItems?.Invoke();
                captureSearch?.Invoke(string.Empty);
                combo.DataSource = items.ToList();
                combo.SelectedIndex = -1;
                combo.Text = string.Empty;
                combo.SelectionStart = 0;
                combo.DroppedDown = true;
            });
        };
    }

    private void ConfigureTextBox(TextBox textBox)
    {
        textBox.BackColor = Color.FromArgb(13, 24, 18);
        textBox.ForeColor = ForeColor;
        textBox.BorderStyle = BorderStyle.FixedSingle;
    }

    private static string TariffLabel(IReadOnlyList<TariffOption> tariffs, int index) =>
        tariffs[index].Price.HasValue ? $"{index} - {tariffs[index]}" : tariffs[index].ToString();

    private static int? ChooseTariff(IWin32Window owner, IReadOnlyList<TariffOption> tariffs, int selectedIndex)
    {
        using var form = new Form
        {
            Text = "Choisir un tarif",
            StartPosition = FormStartPosition.CenterParent,
            Size = new Size(360, 435),
            MinimumSize = new Size(300, 250),
            BackColor = Color.FromArgb(5, 14, 10),
            ForeColor = Color.FromArgb(80, 255, 135)
        };
        var choices = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(12)
        };
        int? selected = null;
        for (var index = 0; index < tariffs.Count; index++)
        {
            var choiceIndex = index;
            var button = MakeButton(TariffLabel(tariffs, index));
            button.AutoSize = false;
            button.Width = 280;
            if (index == selectedIndex)
            {
                button.BackColor = Color.FromArgb(20, 100, 55);
                button.ForeColor = Color.White;
                button.FlatAppearance.BorderSize = 2;
                button.AccessibleDescription = "Tarif actuellement sélectionné";
                form.Shown += (_, _) => button.Focus();
            }
            button.Click += (_, _) =>
            {
                selected = choiceIndex;
                form.DialogResult = DialogResult.OK;
                form.Close();
            };
            choices.Controls.Add(button);
        }
        var cancel = MakeButton("Annuler");
        cancel.AutoSize = false;
        cancel.Width = 280;
        cancel.Click += (_, _) => form.Close();
        form.CancelButton = cancel;
        choices.Controls.Add(cancel);
        form.Controls.Add(choices);
        form.ShowDialog(owner);
        return selected;
    }

    private void SelectArticleTariff(int index)
    {
        var tariff = _tariffs[index];
        _selectedTariffIndex = index;
        _priceSelection.Text = TariffLabel(_tariffs, index);
        _applyingTariff = true;
        try
        {
            if (tariff.Price is decimal price && price > 0)
                _unitPrice.Text = DecimalInput.Format(price);
            else
                _unitPrice.Clear();
            UpdateTtcFromHt();
        }
        finally
        {
            _applyingTariff = false;
        }
    }

    private void MarkArticlePriceAsFreeEntry()
    {
        if (!_applyingTariff && !_updatingPrices && _selectedTariffIndex != 0 && _tariffs.Count > 0)
        {
            _selectedTariffIndex = 0;
            _priceSelection.Text = TariffLabel(_tariffs, 0);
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
