using System.Drawing.Text;
using GestionMsDos.Data;
using GestionMsDos.Domain;

namespace GestionMsDos.Forms;

public sealed class DocumentOutputSettingsForm : Form
{
    private readonly DocumentOutputSettingsRepository _repository;
    private readonly ComboBox _fontFamily = new();
    private readonly NumericUpDown _fontSize = new();
    private readonly Label _preview = new();
    private Font? _previewFont;

    public DocumentOutputSettingsForm(DocumentOutputSettingsRepository repository)
    {
        _repository = repository;
        var settings = repository.Get();
        Text = "Police et taille des documents";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(720, 390);
        MinimumSize = new Size(640, 350);
        BackColor = Color.FromArgb(5, 14, 10);
        ForeColor = Color.FromArgb(80, 255, 135);
        Font = new Font("Consolas", 10);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 5,
            Padding = new Padding(18)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 190));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 46));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 40));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        Controls.Add(layout);

        AddLabel(layout, 0, "Police des documents");
        var fontRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        _fontFamily.DropDownStyle = ComboBoxStyle.DropDownList;
        _fontFamily.Width = 280;
        _fontFamily.BackColor = Color.FromArgb(13, 24, 18);
        _fontFamily.ForeColor = ForeColor;
        using (var fonts = new InstalledFontCollection())
        {
            _fontFamily.Items.AddRange(fonts.Families.Select(family => family.Name)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(name => name, StringComparer.CurrentCultureIgnoreCase)
                .Cast<object>()
                .ToArray());
        }
        var selectedFont = _fontFamily.Items.Cast<string>()
            .FirstOrDefault(name => string.Equals(name, settings.FontFamily, StringComparison.OrdinalIgnoreCase));
        _fontFamily.SelectedItem = selectedFont ?? "Arial";
        _fontFamily.SelectedIndexChanged += (_, _) => UpdatePreview();
        fontRow.Controls.Add(_fontFamily);
        var chooseFont = MakeButton("Parcourir...");
        chooseFont.Click += (_, _) => ChooseFont();
        fontRow.Controls.Add(chooseFont);
        layout.Controls.Add(fontRow, 1, 0);

        AddLabel(layout, 1, "Taille du texte");
        _fontSize.Minimum = 7;
        _fontSize.Maximum = 16;
        _fontSize.DecimalPlaces = 1;
        _fontSize.Increment = 0.5m;
        _fontSize.Value = Math.Clamp(settings.FontSize, _fontSize.Minimum, _fontSize.Maximum);
        _fontSize.Width = 120;
        _fontSize.BackColor = Color.FromArgb(13, 24, 18);
        _fontSize.ForeColor = ForeColor;
        _fontSize.ValueChanged += (_, _) => UpdatePreview();
        layout.Controls.Add(_fontSize, 1, 1);

        AddLabel(layout, 2, "Aperçu");
        _preview.Dock = DockStyle.Fill;
        _preview.BorderStyle = BorderStyle.FixedSingle;
        _preview.TextAlign = ContentAlignment.MiddleCenter;
        _preview.Text = "MARTIN GESCOM  |  FACTURE  |  TOTAL TTC : 120,00 €";
        layout.Controls.Add(_preview, 1, 2);
        layout.SetRowSpan(_preview, 2);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false
        };
        var save = MakeButton("[ENTREE] Enregistrer");
        save.Click += (_, _) => Save();
        var cancel = MakeButton("[ESC] Annuler");
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        actions.Controls.Add(save);
        actions.Controls.Add(cancel);
        layout.Controls.Add(actions, 0, 4);
        layout.SetColumnSpan(actions, 2);
        AcceptButton = save;
        CancelButton = cancel;
        FormClosed += (_, _) => _previewFont?.Dispose();
        UpdatePreview();
    }

    private void ChooseFont()
    {
        using var dialog = new FontDialog
        {
            Font = new Font((string)_fontFamily.SelectedItem!, (float)_fontSize.Value),
            ShowEffects = false,
            ShowColor = false
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        var name = _fontFamily.Items.Cast<string>().FirstOrDefault(item =>
            string.Equals(item, dialog.Font.Name, StringComparison.OrdinalIgnoreCase));
        if (name is null)
        {
            MessageBox.Show(this, "Cette police n'est pas disponible dans la liste des polices installées.",
                "Police indisponible", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        _fontFamily.SelectedItem = name;
        _fontSize.Value = Math.Clamp((decimal)dialog.Font.Size, _fontSize.Minimum, _fontSize.Maximum);
    }

    private void UpdatePreview()
    {
        if (_fontFamily.SelectedItem is not string family)
        {
            return;
        }
        _previewFont?.Dispose();
        _previewFont = new Font(family, (float)_fontSize.Value);
        _preview.Font = _previewFont;
    }

    private void Save()
    {
        try
        {
            if (_fontFamily.SelectedItem is not string family)
            {
                throw new InvalidOperationException("Choisissez une police.");
            }
            _repository.Save(new DocumentOutputSettings
            {
                FontFamily = family,
                FontSize = _fontSize.Value
            });
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, $"Impossible d'enregistrer les paramètres.\n{exception.Message}",
                "Erreur d'enregistrement", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    private static void AddLabel(TableLayoutPanel layout, int row, string text)
    {
        layout.Controls.Add(new Label
        {
            Text = text,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, row);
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
