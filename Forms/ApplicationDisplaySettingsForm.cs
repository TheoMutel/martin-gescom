using GestionMsDos.Data;

namespace GestionMsDos.Forms;

internal sealed class ApplicationDisplaySettingsForm : Form
{
    private readonly ApplicationDisplaySettingsRepository _repository;
    private readonly NumericUpDown _size = new() { Minimum = 8, Maximum = 24, Width = 90 };

    public ApplicationDisplaySettingsForm(ApplicationDisplaySettingsRepository repository)
    {
        _repository = repository;
        Text = "Taille des recherches et tableaux";
        StartPosition = FormStartPosition.CenterParent;
        ClientSize = new Size(480, 200);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = false;
        MinimizeBox = false;
        BackColor = Color.FromArgb(5, 14, 10);
        ForeColor = Color.FromArgb(80, 255, 135);
        Font = new Font("Consolas", 11);
        _size.Value = repository.GetFontSize() ?? 10;

        var layout = new FlowLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(18), FlowDirection = FlowDirection.TopDown, WrapContents = false };
        layout.Controls.Add(new Label { Text = "Taille commune (8 à 24 points)", AutoSize = true });
        layout.Controls.Add(_size);
        layout.Controls.Add(new Label { Text = "Applicable aux recherches et tableaux, pas aux PDF.", AutoSize = true });
        var actions = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        var save = new Button { Text = "Enregistrer", AutoSize = true };
        var reset = new Button { Text = "Par défaut", AutoSize = true };
        var cancel = new Button { Text = "Annuler", AutoSize = true, DialogResult = DialogResult.Cancel };
        save.Click += (_, _) => Save((int)_size.Value);
        reset.Click += (_, _) => Save(null);
        actions.Controls.AddRange([save, reset, cancel]);
        layout.Controls.Add(actions);
        Controls.Add(layout);
        AcceptButton = save;
        CancelButton = cancel;
    }

    private void Save(int? size)
    {
        try
        {
            _repository.SaveFontSize(size);
            ApplicationDisplay.FontSize = size;
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, $"Impossible d'enregistrer la taille de police.\n{exception.Message}",
                "Erreur d'enregistrement", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
