using GestionMsDos.Data;
using GestionMsDos.Domain;
using GestionMsDos.Services;

namespace GestionMsDos.Forms;

public sealed class ArticleListForm : FullscreenForm
{
    private readonly ArticleRepository _repository;
    private readonly DataGridView _grid = new();
    private readonly TextBox _codeSearch = new();
    private readonly TextBox _designationSearch = new();

    public ArticleListForm(ArticleRepository repository)
    {
        _repository = repository;
        Text = "Fichier articles";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1080, 600);
        MinimumSize = new Size(820, 440);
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
        AddSearchField(searchRow, "CODE", _codeSearch, 180);
        AddSearchField(searchRow, "LIBELLÉ", _designationSearch, 260);
        _codeSearch.TextChanged += (_, _) => RefreshRows();
        _designationSearch.TextChanged += (_, _) => RefreshRows();
        layout.Controls.Add(searchRow, 0, 0);

        ConfigureGrid();
        _grid.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Delete)
            {
                return;
            }

            e.Handled = true;
            e.SuppressKeyPress = true;
            DeleteSelected();
        };
        layout.Controls.Add(_grid, 0, 1);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        AddAction(actions, "[INS] Nouveau", AddArticle);
        AddAction(actions, "[CSV] Importer", ImportArticles);
        AddAction(actions, "[IMPRIMER] Catalogue", PrintCatalog);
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
        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Enter && (_codeSearch.Focused || _designationSearch.Focused))
            {
                _grid.Focus();
            }
        };
        RefreshRows();
        ApplicationDisplay.Apply(this, _codeSearch, _designationSearch, _grid);
        layout.RowStyles[0].Height = Math.Max(layout.RowStyles[0].Height, _codeSearch.Height + 12);
        _codeSearch.Focus();
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }

        if (keyData == Keys.Enter && !_codeSearch.Focused && !_designationSearch.Focused)
        {
            EditSelected();
            return true;
        }

        if (keyData == Keys.Insert)
        {
            AddArticle();
            return true;
        }

        if (keyData == Keys.Delete && !_codeSearch.Focused && !_designationSearch.Focused)
        {
            DeleteSelected();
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
        AddColumn("Code article", "Code", 130);
        AddColumn("Désignation", "Designation", 280);
        AddColumn("Note interne", "Notes", 260);
        AddColumn("Code famille", "FamilyCode", 130);
        AddColumn("Code-barres", "Barcode", 150);
        AddColumn("Tarif 1", "Price0", 100);
        AddColumn("Tarif 2", "Price1", 100);
        AddColumn("Tarif 3", "Price2", 100);
        AddColumn("Tarif 4", "Price3", 100);
        AddColumn("Tarif 5", "Price4", 100);
        AddColumn("Tarif 6", "Price5", 100);
    }

    private void AddColumn(string title, string property, int width)
    {
        _grid.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = title,
            DataPropertyName = property,
            Width = width,
            SortMode = DataGridViewColumnSortMode.Automatic,
            DefaultCellStyle = property.StartsWith("Price", StringComparison.Ordinal)
                ? new DataGridViewCellStyle { Format = "N2" }
                : new DataGridViewCellStyle()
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
        _grid.DataSource = _repository.SearchByCodeAndDesignation(_codeSearch.Text, _designationSearch.Text);
    }

    private void AddSearchField(Control parent, string label, TextBox field, int width)
    {
        parent.Controls.Add(new Label { Text = label, AutoSize = true, Padding = new Padding(0, 9, 5, 0) });
        field.Width = width;
        field.Margin = new Padding(0, 3, 16, 0);
        field.BackColor = Color.FromArgb(13, 24, 18);
        field.ForeColor = ForeColor;
        field.BorderStyle = BorderStyle.FixedSingle;
        parent.Controls.Add(field);
    }

    private void AddArticle()
    {
        using var form = new ArticleEditForm();
        if (form.ShowDialog(this) == DialogResult.OK && form.Article is not null)
        {
            SaveArticle(form.Article);
        }
    }

    private void ImportArticles()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Importer le fichier d'articles",
            Filter = "Fichier CSV (*.csv)|*.csv|Tous les fichiers (*.*)|*.*",
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        if (MessageBox.Show(this,
                "Les articles portant un code déjà présent seront mis à jour. Continuer ?",
                "Confirmer l'import", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
        {
            return;
        }

        try
        {
            var count = new ArticleCsvImporter().Import(dialog.FileName);
            RefreshRows();
            MessageBox.Show(this,
                $"{count} articles ont été importés. Les autres données du fichier ont également été conservées.",
                "Import terminé", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Impossible d'importer les articles.\n{ex.Message}",
                "Erreur d'import", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void PrintCatalog()
    {
        var articles = _repository.Search(string.Empty);
        if (articles.Count == 0)
        {
            MessageBox.Show(this, "Aucun article à imprimer.",
                "Catalogue vide", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        using var form = new Form
        {
            Text = "Imprimer le catalogue",
            StartPosition = FormStartPosition.CenterParent,
            Size = new Size(520, 190),
            MinimumSize = new Size(460, 170),
            BackColor = BackColor,
            ForeColor = ForeColor,
            Font = Font
        };
        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 2,
            Padding = new Padding(16)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 150));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        form.Controls.Add(layout);
        layout.Controls.Add(new Label
        {
            Text = "Famille",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);
        var family = new ComboBox
        {
            Dock = DockStyle.Fill,
            DropDownStyle = ComboBoxStyle.DropDownList,
            BackColor = Color.FromArgb(13, 24, 18),
            ForeColor = ForeColor,
            FlatStyle = FlatStyle.Flat
        };
        family.Items.Add("Toutes les familles");
        family.Items.AddRange(articles.Select(article => article.FamilyCode)
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(code => code, StringComparer.CurrentCultureIgnoreCase)
            .Cast<object>()
            .ToArray());
        family.SelectedIndex = 0;
        layout.Controls.Add(family, 1, 0);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft
        };
        var print = new Button
        {
            Text = "[ENTREE] Continuer",
            AutoSize = true,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = BackColor,
            ForeColor = ForeColor
        };
        print.FlatAppearance.BorderColor = ForeColor;
        print.Click += (_, _) => { form.DialogResult = DialogResult.OK; form.Close(); };
        var cancel = new Button
        {
            Text = "[ESC] Annuler",
            AutoSize = true,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = BackColor,
            ForeColor = ForeColor
        };
        cancel.FlatAppearance.BorderColor = ForeColor;
        cancel.Click += (_, _) => { form.DialogResult = DialogResult.Cancel; form.Close(); };
        actions.Controls.Add(print);
        actions.Controls.Add(cancel);
        layout.Controls.Add(actions, 0, 1);
        layout.SetColumnSpan(actions, 2);
        form.AcceptButton = print;
        form.CancelButton = cancel;
        if (form.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var selectedFamily = family.SelectedIndex <= 0 ? null : family.SelectedItem?.ToString();
        try
        {
            ArticleCatalogPrintService.Print(articles, selectedFamily, this);
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Impossible d'imprimer le catalogue.\n{ex.Message}",
                "Erreur d'impression", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void EditSelected()
    {
        if (_grid.CurrentRow?.DataBoundItem is not Article selected)
        {
            return;
        }

        using var form = new ArticleEditForm(selected);
        if (form.ShowDialog(this) == DialogResult.OK && form.Article is not null)
        {
            SaveArticle(form.Article);
        }
    }

    private void SaveArticle(Article article)
    {
        try
        {
            _repository.Save(article);
            RefreshRows();
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, $"Impossible d'enregistrer l'article.\n{ex.Message}",
                "Erreur de sauvegarde", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private void DeleteSelected()
    {
        if (_grid.CurrentRow?.DataBoundItem is not Article selected)
        {
            return;
        }

        if (MessageBox.Show(this, $"Supprimer l'article {selected.Code} - {selected.Designation} ?",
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
            MessageBox.Show(this, $"Impossible de supprimer l'article.\n{ex.Message}",
                "Erreur de suppression", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
