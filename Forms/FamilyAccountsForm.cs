using GestionMsDos.Data;
using GestionMsDos.Domain;

namespace GestionMsDos.Forms;

public sealed class FamilyAccountsForm : Form
{
    private readonly AccountingRepository _repository;
    private readonly DataGridView _grid = new();

    public FamilyAccountsForm(AccountingRepository repository)
    {
        _repository = repository;
        Text = "Comptes de vente par famille";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(820, 560);
        BackColor = Color.FromArgb(5, 14, 10);
        ForeColor = Color.FromArgb(80, 255, 135);
        Font = new Font("Consolas", 11);

        var layout = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(18) };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 70));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        Controls.Add(layout);

        layout.Controls.Add(new Label
        {
            Dock = DockStyle.Fill,
            Text = "COMPTES DE VENTE PAR FAMILLE\nAffectez chaque code famille à un compte (utilisé par l'export compta).",
            TextAlign = ContentAlignment.MiddleCenter
        }, 0, 0);

        _grid.Dock = DockStyle.Fill;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.RowHeadersVisible = false;
        _grid.BackgroundColor = BackColor;
        _grid.DefaultCellStyle.BackColor = Color.FromArgb(13, 24, 18);
        _grid.DefaultCellStyle.ForeColor = ForeColor;
        _grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(30, 90, 55);
        _grid.ColumnHeadersDefaultCellStyle.BackColor = BackColor;
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = ForeColor;
        _grid.EnableHeadersVisualStyles = false;
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "Family", HeaderText = "Code famille", ReadOnly = true, Width = 200
        });
        var accounts = new DataGridViewComboBoxColumn
        {
            Name = "Account",
            HeaderText = "Compte de vente",
            AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill,
            FlatStyle = FlatStyle.Flat,
            DisplayMember = "Display",
            ValueMember = "Code"
        };
        accounts.DataSource = new[] { new { Code = "", Display = "(non affecté)" } }
            .Concat(SalesAccount.All.Select(account => new { account.Code, Display = account.ToString() }))
            .ToList();
        _grid.Columns.Add(accounts);
        ApplicationDisplay.Apply(this, _grid);
        layout.Controls.Add(_grid, 0, 1);

        var assigned = _repository.GetFamilyAccounts()
            .ToDictionary(item => item.FamilyCode, item => item.Account, StringComparer.OrdinalIgnoreCase);
        foreach (var family in _repository.GetKnownFamilyCodes())
        {
            _grid.Rows.Add(family, assigned.GetValueOrDefault(family, string.Empty));
        }

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        var save = MakeButton("[ENTREE] Enregistrer");
        save.Click += (_, _) => Save();
        var cancel = MakeButton("[ESC] Annuler");
        cancel.Click += (_, _) => Close();
        actions.Controls.Add(save);
        actions.Controls.Add(cancel);
        layout.Controls.Add(actions, 0, 2);
        CancelButton = cancel;
    }

    private void Save()
    {
        try
        {
            _grid.EndEdit();
            var items = _grid.Rows.Cast<DataGridViewRow>()
                .Select(row => new FamilyAccount
                {
                    FamilyCode = Convert.ToString(row.Cells["Family"].Value) ?? string.Empty,
                    Account = Convert.ToString(row.Cells["Account"].Value) ?? string.Empty
                })
                .ToList();
            _repository.SaveFamilyAccounts(items);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, $"Impossible d'enregistrer les comptes.\n{exception.Message}",
                "Erreur d'enregistrement", MessageBoxButtons.OK, MessageBoxIcon.Error);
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
