using GestionMsDos.Data;
using GestionMsDos.Services;

namespace GestionMsDos.Forms;

public sealed class AccountingExportForm : Form
{
    private readonly AccountingRepository _repository;
    private readonly AccountingExportService _service;
    private readonly DateTimePicker _from = new() { Format = DateTimePickerFormat.Short, Width = 140 };
    private readonly DateTimePicker _to = new() { Format = DateTimePickerFormat.Short, Width = 140 };
    private readonly CheckBox _onlyNew = new()
    {
        Text = "Seulement les documents non encore exportés",
        Checked = true,
        AutoSize = true
    };
    private readonly Label _summary = new() { AutoSize = true, Padding = new Padding(0, 12, 0, 0) };

    public AccountingExportForm(AccountingRepository repository, AccountingExportService service)
    {
        _repository = repository;
        _service = service;
        Text = "Export comptabilité (Oxygène)";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(640, 360);
        BackColor = Color.FromArgb(5, 14, 10);
        ForeColor = Color.FromArgb(80, 255, 135);
        Font = new Font("Consolas", 11);

        var today = DateTime.Today;
        _from.Value = new DateTime(today.Year, today.Month, 1);
        _to.Value = today;

        var panel = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.TopDown,
            WrapContents = false,
            Padding = new Padding(18)
        };
        Controls.Add(panel);
        panel.Controls.Add(new Label { Text = "Factures et avoirs validés", AutoSize = true });
        panel.Controls.Add(Row("Du :", _from));
        panel.Controls.Add(Row("Au :", _to));
        panel.Controls.Add(_onlyNew);
        panel.Controls.Add(_summary);

        var export = new Button
        {
            Text = "[ENTREE] Exporter sur la clé USB",
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            Margin = new Padding(0, 16, 0, 0)
        };
        export.FlatAppearance.BorderColor = ForeColor;
        export.Click += (_, _) => Export();
        panel.Controls.Add(export);
        AcceptButton = export;

        _from.ValueChanged += (_, _) => RefreshSummary();
        _to.ValueChanged += (_, _) => RefreshSummary();
        _onlyNew.CheckedChanged += (_, _) => RefreshSummary();
        RefreshSummary();
    }

    private static Control Row(string label, Control input)
    {
        var row = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        row.Controls.Add(new Label { Text = label, Width = 60, Padding = new Padding(0, 4, 0, 0) });
        row.Controls.Add(input);
        return row;
    }

    private List<int> SelectedIds() =>
        _repository.GetValidatedSalesDocuments(_from.Value, _to.Value, _onlyNew.Checked)
            .Select(document => document.Id).ToList();

    private void RefreshSummary()
    {
        try
        {
            _summary.Text = $"{SelectedIds().Count} document(s) à exporter.";
        }
        catch (Exception exception)
        {
            _summary.Text = exception.Message;
        }
    }

    private void Export()
    {
        try
        {
            var ids = SelectedIds();
            if (ids.Count == 0)
            {
                MessageBox.Show(this, "Aucun document à exporter sur cette période.", "Export compta",
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var drive = UsbBackupService.FindReadyUsbDrive();
            if (drive is null)
            {
                MessageBox.Show(this, "Aucune clé USB n'a été détectée. Insérez la clé puis réessayez.",
                    "Clé USB requise", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            var result = _service.Export(ids, drive.RootDirectory.FullName);
            MessageBox.Show(this,
                $"{result.DocumentCount} document(s), {result.EntryCount} écriture(s).\n\n" +
                $"Dossier : {result.Directory}\nFichiers Oxygène : ECRIT.CSV + " +
                "CARACTERISTIQUES_COMPTES.CSV (NUMCP;LIBCP)\n\n" +
                "Branchez la clé sur le PC compta.",
                "Export réussi", MessageBoxButtons.OK, MessageBoxIcon.Information);
            RefreshSummary();
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, $"Export impossible.\n{exception.Message}", "Erreur d'export",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }
}
