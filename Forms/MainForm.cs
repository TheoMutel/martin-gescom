using GestionMsDos.Data;
using GestionMsDos.Domain;
using GestionMsDos.Services;

namespace GestionMsDos.Forms;

public sealed class MainForm : FullscreenForm
{
    private readonly Button _clientsButton;
    private readonly Button _articlesButton;
    private readonly List<Button> _moduleButtons = [];
    private readonly ApplicationUpdateService _updateService = new();
    private readonly CancellationTokenSource _updateCancellation = new();
    private readonly Label _status;
    private bool _checkingForUpdate;
    private bool _installingUpdate;
    private int _selectedModule;

    public MainForm()
    {
        Text = "MARTIN GESCOM";
        StartPosition = FormStartPosition.CenterScreen;
        MinimumSize = new Size(900, 600);
        Size = new Size(1120, 740);
        BackColor = Color.FromArgb(5, 14, 10);
        ForeColor = Color.FromArgb(80, 255, 135);
        Font = new Font("Consolas", 11, FontStyle.Regular);
        KeyPreview = true;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 3,
            Padding = new Padding(18),
            BackColor = BackColor
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 75));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        Controls.Add(layout);

        var title = new Label
        {
            Dock = DockStyle.Fill,
            Text = " MARTIN GESCOM",
            Font = new Font("Consolas", 20, FontStyle.Bold),
            ForeColor = Color.FromArgb(80, 255, 135),
            BorderStyle = BorderStyle.FixedSingle,
            TextAlign = ContentAlignment.MiddleLeft,
            Padding = new Padding(12, 0, 0, 0)
        };
        layout.Controls.Add(title, 0, 0);

        var body = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 1,
            Padding = new Padding(0, 16, 0, 16)
        };
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 280));
        body.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.Controls.Add(body, 0, 1);

        var menu = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            AutoScroll = true,
            Padding = new Padding(10),
            BorderStyle = BorderStyle.FixedSingle
        };
        body.Controls.Add(menu, 0, 0);
        _clientsButton = AddModuleButton(menu, "[F1]  FICHIER CLIENTS", OpenClients);
        _articlesButton = AddModuleButton(menu, "[F12] FICHIER ARTICLES", OpenArticles);
        AddModuleButton(menu, "[F2]  FACTURES", () => OpenDocuments(CommercialDocumentType.Invoice));
        AddMenuButton(menu, "[VENTE] COMPTANT", OpenCashSale);
        AddModuleButton(menu, "[F3]  BONS DE LIVRAISON", () => OpenDocuments(CommercialDocumentType.DeliveryNote));
        AddModuleButton(menu, "[F4]  DEVIS", () => OpenDocuments(CommercialDocumentType.Quote));
        AddModuleButton(menu, "[F5]  AVOIRS", () => OpenDocuments(CommercialDocumentType.CreditNote));
        AddModuleButton(menu, "[F6]  GESTION TVA", OpenVatRates);
        AddModuleButton(menu, "[F7]  MISE EN PAGE PDF", OpenDocumentOutputSettings);
        AddMenuButton(menu, "[TAILLE] AFFICHAGE", OpenApplicationDisplaySettings);
        AddMenuButton(menu, "[COMPTES] FAMILLES", OpenFamilyAccounts);
        AddMenuButton(menu, "[EXPORT] COMPTA (USB)", OpenAccountingExport);
        AddMenuButton(menu, "[SAUVEGARDER] DONNÉES", BackupData);
        AddMenuButton(menu, "[IMPORTER] SAUVEGARDE", ImportBackup);
        AddMenuButton(menu, "[MAJ] RECHERCHER MISE À JOUR", CheckForUpdateManually);
        AddMenuButton(menu, "[TEST] HELLO WORLD", ShowHelloWorld);
        AddMenuButton(menu, "[ESC] QUITTER", Close);

        var welcome = new Label
        {
            Dock = DockStyle.Fill,
            Text = """
                   > SYSTEME DE GESTION PRET

                   Sélectionnez un module dans le menu.

                   F1   : fichier clients
                   F12  : fichier articles
                   F2   : factures
                   F3   : bons de livraison
                   F4   : devis
                   F5   : avoirs
                   F6   : gestion des taux de TVA
                   F7   : police et taille des documents
                   Sauvegarder : copier les données sur une clé USB
                   Export compta : écritures pour Oxygène sur clé USB
                   Importer : restaurer une sauvegarde depuis une clé USB
                   ENTREE: ouvrir le module sélectionné
                   ECHAP : revenir / quitter
                   """,
            Padding = new Padding(30),
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Consolas", 14),
            ForeColor = Color.FromArgb(80, 255, 135)
        };
        body.Controls.Add(welcome, 1, 0);

        _status = new Label
        {
            Dock = DockStyle.Fill,
            Text = $"Version {ApplicationUpdateService.CurrentVersion:3}   |   F1 CLIENTS   F12 ARTICLES   F2 FACTURES   F3 BL   F4 DEVIS   F5 AVOIRS   F6 TVA   F7 PDF",
            ForeColor = Color.FromArgb(0, 220, 230),
            TextAlign = ContentAlignment.MiddleLeft
        };
        layout.Controls.Add(_status, 0, 2);

        Shown += async (_, _) =>
        {
            _clientsButton.Focus();
            await CheckForUpdateAsync(silent: true);
        };
        FormClosing += (_, _) => _updateCancellation.Cancel();
        FormClosed += (_, _) =>
        {
            _updateService.Dispose();
            _updateCancellation.Dispose();
        };
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        switch (keyData)
        {
            case Keys.F1:
                _selectedModule = 0;
                OpenClients();
                return true;
            case Keys.F12:
                _selectedModule = 1;
                OpenArticles();
                return true;
            case Keys.F2:
                _selectedModule = 2;
                OpenDocuments(CommercialDocumentType.Invoice);
                return true;
            case Keys.F3:
                _selectedModule = 3;
                OpenDocuments(CommercialDocumentType.DeliveryNote);
                return true;
            case Keys.F4:
                _selectedModule = 4;
                OpenDocuments(CommercialDocumentType.Quote);
                return true;
            case Keys.F5:
                _selectedModule = 5;
                OpenDocuments(CommercialDocumentType.CreditNote);
                return true;
            case Keys.F6:
                _selectedModule = 6;
                OpenVatRates();
                return true;
            case Keys.F7:
                _selectedModule = 7;
                OpenDocumentOutputSettings();
                return true;
            case Keys.Enter:
                if (_selectedModule == 0)
                {
                    OpenClients();
                }
                else if (_selectedModule == 1)
                {
                    OpenArticles();
                }
                else if (_selectedModule == 2)
                {
                    OpenDocuments(CommercialDocumentType.Invoice);
                }
                else if (_selectedModule == 3)
                {
                    OpenDocuments(CommercialDocumentType.DeliveryNote);
                }
                else if (_selectedModule == 4)
                {
                    OpenDocuments(CommercialDocumentType.Quote);
                }
                else if (_selectedModule == 5)
                {
                    OpenDocuments(CommercialDocumentType.CreditNote);
                }
                else if (_selectedModule == 6)
                {
                    OpenVatRates();
                }
                else
                {
                    OpenDocumentOutputSettings();
                }
                return true;
            case Keys.Up:
                _selectedModule = Math.Max(_selectedModule - 1, 0);
                FocusSelectedModule();
                return true;
            case Keys.Down:
                _selectedModule = Math.Min(_selectedModule + 1, _moduleButtons.Count - 1);
                FocusSelectedModule();
                return true;
            case Keys.Escape:
                Close();
                return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private static Button AddMenuButton(Control parent, string text, Action action)
    {
        var button = new Button
        {
            Text = text,
            Width = 240,
            Height = 48,
            Margin = new Padding(0, 0, 0, 12),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(5, 14, 10),
            ForeColor = Color.FromArgb(80, 255, 135),
            Font = new Font("Consolas", 11, FontStyle.Bold),
            TextAlign = ContentAlignment.MiddleLeft
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(80, 255, 135);
        button.Click += (_, _) => action();
        parent.Controls.Add(button);
        return button;
    }

    private Button AddModuleButton(Control parent, string text, Action action)
    {
        var button = AddMenuButton(parent, text, action);
        var moduleIndex = _moduleButtons.Count;
        button.GotFocus += (_, _) => _selectedModule = moduleIndex;
        _moduleButtons.Add(button);
        return button;
    }

    private void OpenClients()
    {
        using var form = new ClientListForm(new ClientRepository());
        form.ShowDialog(this);
    }

    private void OpenArticles()
    {
        using var form = new ArticleListForm(new ArticleRepository());
        form.ShowDialog(this);
    }

    private void OpenDocuments(CommercialDocumentType type)
    {
        using var form = new DocumentListForm(
            new CommercialDocumentRepository(),
            new ClientRepository(),
            new ArticleRepository(),
            type);
        form.ShowDialog(this);
    }

    private void OpenCashSale()
    {
        using var form = new DeliveryNoteEditForm(
            new ClientRepository(), new ArticleRepository(), CommercialDocumentType.Invoice,
            printDocument: CommercialDocumentPrintService.Print, cashSale: true,
            completeCashSale: document => new CommercialDocumentRepository().CompleteCashSale(document));
        if (form.ShowDialog(this) == DialogResult.OK && form.Document is not null)
        {
            OfferCashSalePrint(form.Document, CommercialDocumentPrintService.Print);
        }
    }

    private void OfferCashSalePrint(CommercialDocument document, Action<CommercialDocument, IWin32Window> printDocument)
    {
        var answer = MessageBox.Show(this,
            "Vente comptant validée puis supprimée. Elle ne figure pas dans l'historique ni l'export comptable.\n\nVoulez-vous l'imprimer ?",
            "Vente comptant", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (answer == DialogResult.Yes)
        {
            printDocument(document, this);
        }
    }

    private void OpenVatRates()
    {
        using var form = new VatRateSettingsForm(new VatRateRepository());
        form.ShowDialog(this);
    }

    private void OpenFamilyAccounts()
    {
        using var form = new FamilyAccountsForm(new AccountingRepository());
        form.ShowDialog(this);
    }

    private void OpenAccountingExport()
    {
        using var form = new AccountingExportForm(new AccountingRepository(), new AccountingExportService());
        form.ShowDialog(this);
    }

    private void OpenDocumentOutputSettings()
    {
        using var form = new DocumentOutputSettingsForm(new DocumentOutputSettingsRepository());
        form.ShowDialog(this);
    }

    private void OpenApplicationDisplaySettings()
    {
        try
        {
            using var form = new ApplicationDisplaySettingsForm(new ApplicationDisplaySettingsRepository());
            form.ShowDialog(this);
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, $"Impossible d'ouvrir les réglages d'affichage.\n{exception.Message}",
                "Erreur d'affichage", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private async void CheckForUpdateManually()
    {
        await CheckForUpdateAsync(silent: false);
    }

    private void ShowHelloWorld()
    {
        MessageBox.Show(this,
            "Hello World !\n\nLa mise à jour automatique fonctionne.",
            "Test de mise à jour",
            MessageBoxButtons.OK,
            MessageBoxIcon.Information);
    }

    private async Task CheckForUpdateAsync(bool silent)
    {
        if (_checkingForUpdate || _installingUpdate || IsDisposed)
            return;

        _checkingForUpdate = true;
        _status.Text = $"Version {ApplicationUpdateService.CurrentVersion:3}   |   Recherche de mise à jour...";
        try
        {
            var update = await _updateService.CheckAsync(_updateCancellation.Token);
            if (update is null)
            {
                _status.Text = $"Version {ApplicationUpdateService.CurrentVersion:3}   |   Application à jour";
                if (!silent)
                {
                    MessageBox.Show(this,
                        $"MARTIN GESCOM est à jour.\n\nVersion installée : {ApplicationUpdateService.CurrentVersion:3}",
                        "Aucune mise à jour", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return;
            }

            _status.Text = $"Version {ApplicationUpdateService.CurrentVersion:3}   |   Mise à jour {update.AvailableVersion:3} disponible";
            using var dialog = new ApplicationUpdateForm(update);
            if (dialog.ShowDialog(this) != DialogResult.Yes)
                return;

            var download = MessageBox.Show(this,
                $"Installer la version {update.AvailableVersion:3} ?\n\n" +
                "L'application se fermera, sera mise à jour, puis redémarrera. Vos données seront conservées.",
                "Installer la mise à jour",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Question,
                MessageBoxDefaultButton.Button2);
            if (download != DialogResult.Yes)
                return;

            _installingUpdate = true;
            _status.Text = "Téléchargement et vérification de la mise à jour...";
            await _updateService.PrepareAndLaunchAsync(update, _updateCancellation.Token);
            Close();
        }
        catch (OperationCanceledException)
        {
            if (!IsDisposed)
                _status.Text = $"Version {ApplicationUpdateService.CurrentVersion:3}   |   Vérification annulée";
        }
        catch (Exception exception)
        {
            if (IsDisposed)
                return;
            _status.Text = $"Version {ApplicationUpdateService.CurrentVersion:3}   |   Mise à jour impossible";
            WriteUpdateError(exception);
            if (!silent)
            {
                MessageBox.Show(this,
                    $"Impossible de mettre à jour l'application.\n{exception.Message}",
                    "Erreur de mise à jour",
                    MessageBoxButtons.OK,
                    MessageBoxIcon.Error);
            }
        }
        finally
        {
            _checkingForUpdate = false;
        }
    }

    private static void WriteUpdateError(Exception exception)
    {
        try
        {
            var directory = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "GestionMsDos");
            Directory.CreateDirectory(directory);
            File.AppendAllText(Path.Combine(directory, "update.log"),
                $"[{DateTime.Now:O}] {exception}\r\n");
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private void BackupData()
    {
        DriveInfo? drive;
        while (true)
        {
            try
            {
                drive = UsbBackupService.FindReadyUsbDrive();
            }
            catch (Exception exception)
            {
                MessageBox.Show(this,
                    $"Impossible de rechercher une clé USB.\n{exception.Message}",
                    "Erreur de sauvegarde", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (drive is not null)
            {
                break;
            }

            if (MessageBox.Show(this,
                    "Aucune clé USB n'a été détectée. Insérez une clé USB, puis choisissez Oui pour réessayer.",
                    "Clé USB requise", MessageBoxButtons.YesNo, MessageBoxIcon.Information,
                    MessageBoxDefaultButton.Button1) != DialogResult.Yes)
            {
                return;
            }
        }

        try
        {
            var backupDirectory = UsbBackupService.CreateBackup(drive);
            MessageBox.Show(this,
                $"Sauvegarde terminée.\n\nDossier : {backupDirectory}",
                "Sauvegarde réussie", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception exception)
        {
            MessageBox.Show(this,
                $"Impossible d'effectuer la sauvegarde.\n{exception.Message}",
                "Erreur de sauvegarde", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void ImportBackup()
    {
        DriveInfo? drive;
        while (true)
        {
            try
            {
                drive = UsbBackupService.FindReadyUsbDrive();
            }
            catch (Exception exception)
            {
                MessageBox.Show(this,
                    $"Impossible de rechercher une clé USB.\n{exception.Message}",
                    "Erreur d'import", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return;
            }

            if (drive is not null)
            {
                break;
            }

            if (MessageBox.Show(this,
                    "Aucune clé USB n'a été détectée. Insérez une clé USB, puis choisissez Oui pour réessayer.",
                    "Clé USB requise", MessageBoxButtons.YesNo, MessageBoxIcon.Information,
                    MessageBoxDefaultButton.Button1) != DialogResult.Yes)
            {
                return;
            }
        }

        using var dialog = new OpenFileDialog
        {
            Title = "Sélectionner la sauvegarde à importer",
            InitialDirectory = drive.RootDirectory.FullName,
            FileName = "gestion.db",
            Filter = "Sauvegarde MARTIN GESCOM (gestion.db)|gestion.db",
            CheckFileExists = true,
            Multiselect = false
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var selectedFile = Path.GetFullPath(dialog.FileName);
        var selectedDirectory = Path.GetDirectoryName(selectedFile);
        if (!string.Equals(Path.GetFileName(selectedFile), "gestion.db", StringComparison.OrdinalIgnoreCase)
            || !string.Equals(
                Path.GetPathRoot(selectedFile),
                drive.RootDirectory.FullName,
                StringComparison.OrdinalIgnoreCase)
            || selectedDirectory is null
            || !Path.GetFileName(selectedDirectory).StartsWith("Sauvegarde_", StringComparison.OrdinalIgnoreCase))
        {
            MessageBox.Show(this,
                "Sélectionnez le fichier gestion.db situé dans un dossier de sauvegarde créé par l'application sur cette clé USB.",
                "Sauvegarde invalide", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        if (MessageBox.Show(this,
                "L'import va remplacer toutes les données actuelles (factures, devis, avoirs, BL, clients et articles). Cette opération est irréversible.\n\nContinuer ?",
                "Confirmer le remplacement des données",
                MessageBoxButtons.YesNo,
                MessageBoxIcon.Warning,
                MessageBoxDefaultButton.Button2) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            if (!drive.IsReady)
            {
                throw new IOException("La clé USB n'est plus disponible.");
            }

            Database.RestoreFrom(selectedFile);
            Database.Initialize();
            ApplicationDisplay.FontSize = new ApplicationDisplaySettingsRepository().GetFontSize();
            MessageBox.Show(this,
                "La sauvegarde a été importée. Les données actuelles ont été remplacées.",
                "Import terminé", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception exception)
        {
            MessageBox.Show(this,
                $"Impossible d'importer la sauvegarde.\n{exception.Message}",
                "Erreur d'import", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void FocusSelectedModule()
    {
        var button = _moduleButtons[_selectedModule];
        button.Focus();
        if (button.Parent is ScrollableControl menu)
        {
            menu.ScrollControlIntoView(button);
        }
    }
}
