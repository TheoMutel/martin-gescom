using System.Diagnostics;
using GestionMsDos.Data;
using GestionMsDos.Domain;
using GestionMsDos.Services;

namespace GestionMsDos.Forms;

public sealed class DocumentListForm : Form
{
    private readonly CommercialDocumentRepository _documentRepository;
    private readonly ClientRepository _clientRepository;
    private readonly ArticleRepository _articleRepository;
    private readonly CommercialDocumentType _documentType;
    private readonly DataGridView _grid = new();
    private readonly TextBox _search = new();

    public DocumentListForm(
        CommercialDocumentRepository documentRepository,
        ClientRepository clientRepository,
        ArticleRepository articleRepository,
        CommercialDocumentType documentType)
    {
        _documentRepository = documentRepository;
        _clientRepository = clientRepository;
        _articleRepository = articleRepository;
        _documentType = documentType;
        Text = documentType switch
        {
            CommercialDocumentType.Invoice => "Factures",
            CommercialDocumentType.DeliveryNote => "Bons de livraison",
            CommercialDocumentType.Quote => "Devis",
            CommercialDocumentType.CreditNote => "Avoirs",
            _ => throw new ArgumentOutOfRangeException(nameof(documentType))
        };
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1180, 680);
        MinimumSize = new Size(900, 500);
        BackColor = Color.FromArgb(5, 14, 10);
        ForeColor = Color.FromArgb(80, 255, 135);
        Font = new Font("Consolas", 10);
        KeyPreview = true;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(12)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 108));
        Controls.Add(layout);

        var searchRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        searchRow.Controls.Add(new Label
        {
            Text = "RECHERCHE (N° / CODE CLIENT / FAMILLE)  ",
            AutoSize = true,
            Padding = new Padding(0, 9, 0, 0)
        });
        _search.Width = 440;
        _search.Margin = new Padding(0, 3, 0, 0);
        _search.BackColor = Color.FromArgb(13, 24, 18);
        _search.ForeColor = ForeColor;
        _search.BorderStyle = BorderStyle.FixedSingle;
        _search.TextChanged += (_, _) => RefreshRows();
        searchRow.Controls.Add(_search);
        layout.Controls.Add(searchRow, 0, 0);

        ConfigureGrid();
        layout.Controls.Add(_grid, 0, 1);

        var actions = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 2
        };
        actions.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        actions.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        var creationActions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        switch (documentType)
        {
            case CommercialDocumentType.Invoice:
                AddAction(creationActions, "[INS] Nouvelle facture", () => CreateDraftDocument(CommercialDocumentType.Invoice));
                break;
            case CommercialDocumentType.DeliveryNote:
                AddAction(creationActions, "[INS] Nouveau BL", CreateDeliveryNote);
                AddAction(creationActions, "[F4] Regrouper BL", AddSelectedDeliveryNotes);
                break;
            case CommercialDocumentType.Quote:
                AddAction(creationActions, "[F2] Nouveau devis", () => CreateDraftDocument(CommercialDocumentType.Quote));
                break;
            case CommercialDocumentType.CreditNote:
                AddAction(creationActions, "[F3] Nouvel avoir", () => CreateDraftDocument(CommercialDocumentType.CreditNote));
                break;
        }
        actions.Controls.Add(creationActions, 0, 0);
        var finalizationActions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        AddAction(finalizationActions, "[F6] Valider brouillon", ValidateSelected);
        AddAction(finalizationActions, "[N°] Modifier suffixe brouillon", EditSelectedDraftNumber);
        AddAction(finalizationActions, "[PDF] Exporter", ExportSelected);
        AddAction(finalizationActions, "[ESC] Fermer", Close);
        actions.Controls.Add(finalizationActions, 0, 1);
        layout.Controls.Add(actions, 0, 2);

        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                if (e.ColumnIndex >= 0
                    && _grid.Columns[e.ColumnIndex].DataPropertyName == nameof(CommercialDocumentSummary.Number))
                {
                    EditSelectedDraftNumber();
                }
                else
                {
                    EditSelectedDraft();
                }
            }
        };
        RefreshRows();
        _search.Focus();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }
        if (keyData == Keys.Insert && _documentType == CommercialDocumentType.Invoice)
        {
            CreateDraftDocument(CommercialDocumentType.Invoice);
            return true;
        }
        if (keyData == Keys.Insert && _documentType == CommercialDocumentType.DeliveryNote)
        {
            CreateDeliveryNote();
            return true;
        }
        if (keyData == Keys.F2 && _documentType == CommercialDocumentType.Quote)
        {
            CreateDraftDocument(CommercialDocumentType.Quote);
            return true;
        }
        if (keyData == Keys.F3 && _documentType == CommercialDocumentType.CreditNote)
        {
            CreateDraftDocument(CommercialDocumentType.CreditNote);
            return true;
        }
        if (keyData == Keys.F4 && _documentType == CommercialDocumentType.DeliveryNote)
        {
            AddSelectedDeliveryNotes();
            return true;
        }
        if (keyData == Keys.F6)
        {
            ValidateSelected();
            return true;
        }
        if (keyData == Keys.Enter && _search.Focused)
        {
            RefreshRows();
            if (_grid.Rows.Count > 0)
            {
                _grid.CurrentCell = _grid.Rows[0].Cells[0];
            }
            _grid.Focus();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void ConfigureGrid()
    {
        _grid.Dock = DockStyle.Fill;
        _grid.ReadOnly = true;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.MultiSelect = true;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.AutoGenerateColumns = false;
        _grid.BackgroundColor = BackColor;
        _grid.GridColor = Color.FromArgb(28, 75, 48);
        _grid.EnableHeadersVisualStyles = false;
        _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(0, 65, 75);
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(0, 235, 245);
        _grid.DefaultCellStyle.BackColor = BackColor;
        _grid.DefaultCellStyle.ForeColor = ForeColor;
        _grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(20, 80, 45);
        _grid.DefaultCellStyle.SelectionForeColor = Color.White;
        AddColumn("Type", nameof(CommercialDocumentSummary.TypeLabel), 190);
        AddColumn("Numéro", nameof(CommercialDocumentSummary.Number), 190);
        AddColumn("Date", nameof(CommercialDocumentSummary.Date), 100, "d");
        AddColumn("Client", nameof(CommercialDocumentSummary.ClientDisplay), 260);
        AddColumn("Total HT", nameof(CommercialDocumentSummary.TotalHt), 115, "N2");
        AddColumn("Total TTC", nameof(CommercialDocumentSummary.TotalTtc), 115, "N2");
        AddColumn("État", nameof(CommercialDocumentSummary.StatusLabel), 125);
    }

    private void AddColumn(string title, string property, int width, string? format = null)
    {
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = title,
            DataPropertyName = property,
            Width = width,
            DefaultCellStyle = format is null
                ? new DataGridViewCellStyle()
                : new DataGridViewCellStyle { Format = format }
        });
    }

    private static void AddAction(Control parent, string text, Action action)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(5, 14, 10),
            ForeColor = Color.FromArgb(80, 255, 135),
            Margin = new Padding(0, 0, 8, 4)
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(80, 255, 135);
        button.Click += (_, _) => action();
        parent.Controls.Add(button);
    }

    private void RefreshRows()
    {
        _grid.DataSource = _documentRepository.Search(_search.Text)
            .Where(document => document.Type == _documentType)
            .ToList();
    }

    private void CreateDeliveryNote()
    {
        using var form = new DeliveryNoteEditForm(
            _clientRepository,
            _articleRepository,
            CommercialDocumentType.DeliveryNote,
            printDocument: document => CommercialDocumentPrintService.Print(document, this));
        var result = form.ShowDialog(this);
        if (form.Document is null
            || (result != DialogResult.OK && !form.WasClosedAsDraft))
        {
            return;
        }

        try
        {
            if (!CompleteMissingDocumentArticles(form.Document))
            {
                return;
            }
            _documentRepository.SaveDeliveryNote(form.Document);
            RefreshRows();
        }
        catch (Exception ex)
        {
            ShowError($"Impossible d'enregistrer le bon de livraison.\n{ex.Message}", "Erreur de sauvegarde");
        }
    }

    private void CreateDraftDocument(CommercialDocumentType type)
    {
        using var form = new DeliveryNoteEditForm(
            _clientRepository, _articleRepository, type, printDocument: document =>
                CommercialDocumentPrintService.Print(document, this));
        var result = form.ShowDialog(this);
        if (form.Document is null
            || (result != DialogResult.OK && !form.WasClosedAsDraft))
        {
            return;
        }

        try
        {
            if (!CompleteMissingDocumentArticles(form.Document))
            {
                return;
            }
            _documentRepository.SaveDraftDocument(form.Document);
            RefreshRows();
        }
        catch (Exception ex)
        {
            ShowError($"Impossible d'enregistrer le brouillon.\n{ex.Message}", "Erreur de sauvegarde");
        }
    }

    private void EditSelectedDraft()
    {
        if (_grid.CurrentRow?.DataBoundItem is not CommercialDocumentSummary selected)
        {
            return;
        }
        if (selected.IsValidated)
        {
            MessageBox.Show(this,
                "Ce document est validé et verrouillé. Utilisez le bouton PDF pour l'exporter.",
                "Document verrouillé", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            var document = _documentRepository.GetById(selected.Id);
            using var form = new DeliveryNoteEditForm(
                _clientRepository,
                _articleRepository,
                document.Type,
                document,
                printDocument: draft => CommercialDocumentPrintService.Print(draft, this));
            var result = form.ShowDialog(this);
            if (form.Document is null
                || (result != DialogResult.OK
                    && !form.WasClosedAsDraft))
            {
                return;
            }

            if (!CompleteMissingDocumentArticles(form.Document))
            {
                return;
            }
            _documentRepository.UpdateDraftDocument(form.Document);
            RefreshRows();
        }
        catch (Exception ex)
        {
            ShowError($"Impossible de modifier le brouillon.\n{ex.Message}", "Erreur de modification");
        }
    }

    private bool CompleteMissingDocumentArticles(CommercialDocument document)
    {
        var catalogCodes = _articleRepository.Search(string.Empty)
            .Select(article => article.Code)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var missingArticles = document.Lines
            .Where(line => !string.IsNullOrWhiteSpace(line.ArticleCode))
            .GroupBy(line => line.ArticleCode, StringComparer.OrdinalIgnoreCase)
            .Where(group => !catalogCodes.Contains(group.Key))
            .ToList();

        foreach (var group in missingArticles)
        {
            var line = group.First();
            var initialArticle = new Article
            {
                Code = line.ArticleCode,
                FamilyCode = line.FamilyCode,
                Designation = line.Designation,
                Price0 = line.UnitPriceHt
            };
            using var form = new ArticleEditForm(initialArticle, allowSkip: true);
            if (form.ShowDialog(this) != DialogResult.OK || form.Article is not Article article)
            {
                continue;
            }

            try
            {
                _articleRepository.Save(article);
            }
            catch (Exception ex)
            {
                ShowError($"Impossible d'enregistrer l'article {article.Code} au catalogue.\n{ex.Message}",
                    "Erreur d'enregistrement de l'article");
                return false;
            }

            catalogCodes.Add(article.Code);
            foreach (var documentLine in group)
            {
                documentLine.FamilyCode = article.FamilyCode;
                documentLine.Designation = article.Designation;
            }
        }

        return true;
    }

    private void AddSelectedDeliveryNotes()
    {
        var selected = GetSelectedDocuments();
        if (selected.Count == 0
            || selected.Any(document => document.Type != CommercialDocumentType.DeliveryNote))
        {
            MessageBox.Show(this, "Sélectionnez un ou plusieurs bons de livraison.",
                "Sélection invalide", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            var invoiceId = _documentRepository.AddDeliveryNotesToDraftInvoice(
                selected.Select(document => document.Id).ToArray());
            RefreshRows();
            var invoice = _documentRepository.GetById(invoiceId);
            MessageBox.Show(this,
                $"{selected.Count} bon(s) de livraison sont regroupés dans {invoice.Number}.\n" +
                "Ajoutez éventuellement les frais, puis validez la facture avec F6.",
                "Facture brouillon mise à jour", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            ShowError($"Impossible de regrouper les bons de livraison.\n{ex.Message}", "Erreur de regroupement");
        }
    }

    private void EditSelectedDraftNumber()
    {
        if (_grid.CurrentRow?.DataBoundItem is not CommercialDocumentSummary selected)
        {
            MessageBox.Show(this, "Sélectionnez un document brouillon.",
                "Aucun document sélectionné", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (selected.IsValidated)
        {
            MessageBox.Show(this, "Le numéro d'un document validé ne peut pas être modifié.",
                "Document verrouillé", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var separatorIndex = selected.Number.LastIndexOf('-');
        if (separatorIndex < 0 || separatorIndex == selected.Number.Length - 1)
        {
            ShowError("Le numéro de brouillon n'a pas le format attendu.", "Numéro de brouillon invalide");
            return;
        }

        var prefix = selected.Number[..(separatorIndex + 1)];
        var suffix = selected.Number[(separatorIndex + 1)..];
        using var form = new Form
        {
            Text = "Modifier le numéro du brouillon",
            StartPosition = FormStartPosition.CenterParent,
            Size = new Size(620, 220),
            MinimumSize = new Size(560, 190),
            BackColor = BackColor,
            ForeColor = ForeColor,
            Font = Font
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(18)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 185));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        form.Controls.Add(layout);

        layout.Controls.Add(new Label
        {
            Text = "Partie fixe",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);
        layout.Controls.Add(new Label
        {
            Text = prefix,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 1, 0);
        layout.Controls.Add(new Label
        {
            Text = "Numéro après le tiret",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 1);
        var suffixInput = new TextBox
        {
            Text = suffix,
            MaxLength = 20,
            Width = 180,
            BackColor = Color.FromArgb(13, 24, 18),
            ForeColor = ForeColor,
            BorderStyle = BorderStyle.FixedSingle,
            Anchor = AnchorStyles.Left
        };
        layout.Controls.Add(suffixInput, 1, 1);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom,
            Height = 48,
            FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(10, 4, 10, 4)
        };
        var save = new Button
        {
            Text = "[ENTREE] Enregistrer",
            AutoSize = true,
            Height = 34,
            FlatStyle = FlatStyle.Flat,
            BackColor = BackColor,
            ForeColor = ForeColor
        };
        save.FlatAppearance.BorderColor = ForeColor;
        save.Click += (_, _) =>
        {
            var newSuffix = suffixInput.Text.Trim();
            if (newSuffix.Length == 0 || !newSuffix.All(char.IsAsciiDigit))
            {
                MessageBox.Show(form, "Saisissez uniquement des chiffres après le tiret.",
                    "Numéro invalide", MessageBoxButtons.OK, MessageBoxIcon.Information);
                suffixInput.Focus();
                return;
            }

            try
            {
                    _documentRepository.UpdateDraftDocumentNumber(selected.Id, newSuffix);
                form.DialogResult = DialogResult.OK;
                form.Close();
                RefreshRows();
            }
            catch (Exception ex)
            {
                    ShowError($"Impossible de modifier le numéro du brouillon.\n{ex.Message}", "Erreur de numérotation");
            }
        };
        var cancel = new Button
        {
            Text = "[ESC] Annuler",
            AutoSize = true,
            Height = 34,
            FlatStyle = FlatStyle.Flat,
            BackColor = BackColor,
            ForeColor = ForeColor
        };
        cancel.FlatAppearance.BorderColor = ForeColor;
        cancel.Click += (_, _) => { form.DialogResult = DialogResult.Cancel; form.Close(); };
        actions.Controls.Add(save);
        actions.Controls.Add(cancel);
        form.Controls.Add(actions);
        form.AcceptButton = save;
        form.CancelButton = cancel;
        form.ShowDialog(this);
    }

    private void ValidateSelected()
    {
        if (_grid.CurrentRow?.DataBoundItem is not CommercialDocumentSummary selected)
        {
            MessageBox.Show(this, "Sélectionnez un document brouillon à valider.",
                "Aucun document sélectionné", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (selected.IsValidated)
        {
            MessageBox.Show(this, "Ce document est déjà validé ou ne peut pas être validé depuis cette liste.",
                "Validation impossible", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var label = selected.Type switch
        {
            CommercialDocumentType.Invoice => "la facture",
            CommercialDocumentType.DeliveryNote => "le bon de livraison",
            CommercialDocumentType.CreditNote => "l'avoir",
            _ => "le devis"
        };
        if (MessageBox.Show(
                this,
                $"Acceptez-vous {label} ?\nUne fois validé, le document sera verrouillé.",
                "Confirmation de validation",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            _documentRepository.ValidateDocument(selected.Id);
            RefreshRows();
        }
        catch (Exception ex)
        {
            ShowError($"Impossible de valider le document.\n{ex.Message}", "Erreur de validation");
            return;
        }

        if (selected.Type == CommercialDocumentType.Invoice)
        {
            if (MessageBox.Show(
                    this,
                    "La facture est validée. Voulez-vous l'imprimer maintenant ?",
                    "Imprimer la facture",
                    MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) != DialogResult.Yes)
            {
                return;
            }

            try
            {
                var invoice = _documentRepository.GetById(selected.Id);
                CommercialDocumentPrintService.Print(invoice, this);
            }
            catch (Exception ex)
            {
                ShowError($"La facture est validée, mais son impression a échoué.\n{ex.Message}",
                    "Erreur d'impression");
            }
            return;
        }

        ExportPdf(selected.Id);
    }

    private List<CommercialDocumentSummary> GetSelectedDocuments()
    {
        return _grid.SelectedRows
            .Cast<DataGridViewRow>()
            .Select(row => row.DataBoundItem)
            .OfType<CommercialDocumentSummary>()
            .ToList();
    }

    private void ExportSelected()
    {
        if (_grid.CurrentRow?.DataBoundItem is not CommercialDocumentSummary selected)
        {
            return;
        }

        ExportPdf(selected.Id);
    }

    private void ExportPdf(int id)
    {
        CommercialDocument document;
        try
        {
            document = _documentRepository.GetById(id);
        }
        catch (Exception ex)
        {
            ShowError($"Impossible de charger le document.\n{ex.Message}", "Erreur de lecture");
            return;
        }

        var outputDirectory = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            "GestionMsDos");
        try
        {
            Directory.CreateDirectory(outputDirectory);
        }
        catch (Exception ex)
        {
            ShowError($"Impossible de préparer le dossier d'export PDF.\n{ex.Message}", "Erreur d'export");
            return;
        }

        using var dialog = new SaveFileDialog
        {
            Title = "Exporter le document en PDF",
            InitialDirectory = outputDirectory,
            FileName = $"{document.Number}.pdf",
            Filter = "Document PDF (*.pdf)|*.pdf",
            DefaultExt = "pdf",
            AddExtension = true,
            OverwritePrompt = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            CommercialDocumentPdfGenerator.Save(document, dialog.FileName);
            Process.Start(new ProcessStartInfo(dialog.FileName) { UseShellExecute = true });
        }
        catch (Exception ex)
        {
            ShowError($"Impossible de générer ou d'ouvrir le PDF.\n{ex.Message}", "Erreur d'export");
        }
    }

    private void ShowError(string message, string title)
    {
        MessageBox.Show(this, message, title, MessageBoxButtons.OK, MessageBoxIcon.Error);
    }
}
