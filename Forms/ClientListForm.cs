using GestionMsDos.Data;
using GestionMsDos.Domain;

namespace GestionMsDos.Forms;

public sealed class ClientListForm : Form
{
    private readonly ClientRepository _repository;
    private readonly DataGridView _grid = new();
    private readonly TextBox _search = new();

    public ClientListForm(ClientRepository repository)
    {
        _repository = repository;
        Text = "Fichier clients";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(980, 600);
        MinimumSize = new Size(760, 440);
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
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 58));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 54));
        Controls.Add(layout);

        var searchRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        searchRow.Controls.Add(new Label
        {
            Text = "RECHERCHE  ",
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

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        AddAction(actions, "[INS] Nouveau", AddClient);
        AddAction(actions, "[ENTREE] Modifier", EditSelected);
        AddAction(actions, "[SUPPR] Supprimer", DeleteSelected);
        AddAction(actions, "[ESC] Fermer", Close);
        layout.Controls.Add(actions, 0, 2);

        _grid.CellDoubleClick += (_, e) =>
        {
            if (e.RowIndex >= 0)
            {
                EditSelected();
            }
        };
        KeyDown += HandleKeys;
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

        if (keyData == Keys.Enter && !_search.Focused)
        {
            EditSelected();
            return true;
        }

        if (keyData == Keys.Insert)
        {
            AddClient();
            return true;
        }

        if (keyData == Keys.Delete && !_search.Focused)
        {
            DeleteSelected();
            return true;
        }

        return base.ProcessCmdKey(ref msg, keyData);
    }

    private void HandleKeys(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter && _search.Focused)
        {
            _grid.Focus();
        }
    }

    private void ConfigureGrid()
    {
        _grid.Dock = DockStyle.Fill;
        _grid.ReadOnly = true;
        _grid.AllowUserToAddRows = false;
        _grid.AllowUserToDeleteRows = false;
        _grid.MultiSelect = false;
        _grid.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _grid.AutoGenerateColumns = false;
        _grid.BackgroundColor = Color.FromArgb(5, 14, 10);
        _grid.GridColor = Color.FromArgb(28, 75, 48);
        _grid.EnableHeadersVisualStyles = false;
        _grid.ColumnHeadersDefaultCellStyle.BackColor = Color.FromArgb(0, 65, 75);
        _grid.ColumnHeadersDefaultCellStyle.ForeColor = Color.FromArgb(0, 235, 245);
        _grid.DefaultCellStyle.BackColor = Color.FromArgb(5, 14, 10);
        _grid.DefaultCellStyle.ForeColor = Color.FromArgb(80, 255, 135);
        _grid.DefaultCellStyle.SelectionBackColor = Color.FromArgb(20, 80, 45);
        _grid.DefaultCellStyle.SelectionForeColor = Color.White;
        AddColumn("Code", "Code", 120);
        AddColumn("Nom / raison sociale", "Name", 260);
        AddColumn("Code postal", "PostalCode", 110);
        AddColumn("Ville", "City", 190);
        AddColumn("Téléphone fixe", "Phone", 145);
        AddColumn("Portable", "MobilePhone", 145);
        AddColumn("Prix BL", "ShowPrices", 75);
    }

    private void AddColumn(string title, string property, int width)
    {
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = title,
            DataPropertyName = property,
            Width = width,
            SortMode = DataGridViewColumnSortMode.Automatic
        });
    }

    private static void AddAction(Control parent, string text, Action action)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            Height = 38,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(5, 14, 10),
            ForeColor = Color.FromArgb(80, 255, 135),
            Margin = new Padding(0, 0, 8, 0)
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(80, 255, 135);
        button.Click += (_, _) => action();
        parent.Controls.Add(button);
    }

    private void RefreshRows()
    {
        _grid.DataSource = _repository.Search(_search.Text);
    }

    private void AddClient()
    {
        using var form = new ClientEditForm();
        if (form.ShowDialog(this) == DialogResult.OK && form.Client is not null)
        {
            SaveClient(form.Client);
        }
    }

    private void EditSelected()
    {
        if (_grid.CurrentRow?.DataBoundItem is not Client selected)
        {
            return;
        }

        using var form = new ClientEditForm(selected);
        if (form.ShowDialog(this) == DialogResult.OK && form.Client is not null)
        {
            SaveClient(form.Client);
        }
    }

    private void SaveClient(Client client)
    {
        try
        {
            _repository.Save(client);
            RefreshRows();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Impossible d'enregistrer le client.\n{ex.Message}",
                "Erreur de sauvegarde", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void DeleteSelected()
    {
        if (_grid.CurrentRow?.DataBoundItem is not Client selected)
        {
            return;
        }

        if (MessageBox.Show(this, $"Supprimer le client {selected.Code} - {selected.Name} ?",
                "Confirmation", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            _repository.Delete(selected.Code);
            RefreshRows();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Impossible de supprimer le client.\n{ex.Message}",
                "Erreur de suppression", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
