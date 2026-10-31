using GestionMsDos.Data;
using GestionMsDos.Domain;

namespace GestionMsDos.Forms;

public sealed class MainForm : Form
{
    private readonly Panel _curtain;
    private readonly Button _clientsButton;
    private readonly Button _articlesButton;
    private readonly List<Button> _moduleButtons = [];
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
        AddModuleButton(menu, "[F3]  BONS DE LIVRAISON", () => OpenDocuments(CommercialDocumentType.DeliveryNote));
        AddModuleButton(menu, "[F4]  DEVIS", () => OpenDocuments(CommercialDocumentType.Quote));
        AddModuleButton(menu, "[F5]  AVOIRS", () => OpenDocuments(CommercialDocumentType.CreditNote));
        AddModuleButton(menu, "[F6]  GESTION TVA", OpenVatRates);
        AddModuleButton(menu, "[F7]  POLICE / TAILLE PDF", OpenDocumentOutputSettings);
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
                   ENTREE: ouvrir le module sélectionné
                   ECHAP : revenir / quitter
                   V    : masquer / afficher l'écran

                   Les données sont enregistrées localement sur ce PC.
                   """,
            Padding = new Padding(30),
            BorderStyle = BorderStyle.FixedSingle,
            Font = new Font("Consolas", 14),
            ForeColor = Color.FromArgb(80, 255, 135)
        };
        body.Controls.Add(welcome, 1, 0);

        var status = new Label
        {
            Dock = DockStyle.Fill,
            Text = "F1 CLIENTS   F12 ARTICLES   F2 FACTURES   F3 BL   F4 DEVIS   F5 AVOIRS   F6 TVA   F7 PDF",
            ForeColor = Color.FromArgb(0, 220, 230),
            TextAlign = ContentAlignment.MiddleLeft
        };
        layout.Controls.Add(status, 0, 2);

        _curtain = new Panel
        {
            Dock = DockStyle.Fill,
            BackColor = Color.Black,
            Visible = false,
            Cursor = Cursors.Hand
        };
        _curtain.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = "ECRAN MASQUE\nAppuyez sur une touche pour reprendre",
            ForeColor = Color.White,
            Font = new Font("Consolas", 16),
            TextAlign = ContentAlignment.MiddleCenter
        });
        Controls.Add(_curtain);
        _curtain.BringToFront();
        Shown += (_, _) => _clientsButton.Focus();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (_curtain.Visible)
        {
            _curtain.Visible = false;
            return true;
        }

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
            case Keys.V:
                _curtain.Visible = true;
                _curtain.BringToFront();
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

    private void OpenVatRates()
    {
        using var form = new VatRateSettingsForm(new VatRateRepository());
        form.ShowDialog(this);
    }

    private void OpenDocumentOutputSettings()
    {
        using var form = new DocumentOutputSettingsForm(new DocumentOutputSettingsRepository());
        form.ShowDialog(this);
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
