using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Forms;

namespace OxygeneUsbImport;

public sealed class MainForm : Form
{
    private static readonly string SettingsPath =
        Path.Combine(AppContext.BaseDirectory, "oxygene-usb-import.json");

    private readonly TextBox _oxygeneExecutable = new() { ReadOnly = true, Width = 500 };
    private readonly ListBox _exports = new() { Dock = DockStyle.Fill };
    private readonly HashSet<string> _failedImports = new(StringComparer.OrdinalIgnoreCase);
    private readonly Label _status = new() { AutoSize = true, ForeColor = Color.FromArgb(80, 255, 135) };
    private readonly Button _import = new()
    {
        Text = "[ENTREE] Importer ECRIT.CSV dans Oxygène",
        AutoSize = true,
        FlatStyle = FlatStyle.Flat
    };

    public MainForm()
    {
        Text = "MARTIN GESCOM - Envoi Oxygène";
        StartPosition = FormStartPosition.CenterScreen;
        Size = new Size(760, 440);
        MinimumSize = new Size(680, 380);
        BackColor = Color.FromArgb(5, 14, 10);
        ForeColor = Color.FromArgb(80, 255, 135);
        Font = new Font("Segoe UI", 10);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 5,
            Padding = new Padding(16)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        Controls.Add(layout);

        layout.Controls.Add(new Label
        {
            Text = "Oxygène doit être installé ou ouvert. Le logiciel pilote automatiquement sa fenêtre d'import.",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);

        var executableRow = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        _oxygeneExecutable.BackColor = Color.FromArgb(13, 24, 18);
        _oxygeneExecutable.ForeColor = ForeColor;
        executableRow.Controls.Add(new Label
        {
            Text = "Application Oxygène :",
            AutoSize = true,
            Padding = new Padding(0, 7, 6, 0)
        });
        executableRow.Controls.Add(_oxygeneExecutable);
        var choose = MakeButton("Choisir oxygovl.exe...");
        choose.Click += (_, _) => ChooseOxygeneExecutable();
        executableRow.Controls.Add(choose);
        layout.Controls.Add(executableRow, 0, 1);

        _exports.BackColor = Color.FromArgb(13, 24, 18);
        _exports.ForeColor = ForeColor;
        layout.Controls.Add(_exports, 0, 2);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft,
            WrapContents = false
        };
        _import.FlatAppearance.BorderColor = ForeColor;
        _import.Click += (_, _) => ImportSelected();
        var refresh = MakeButton("Actualiser");
        refresh.Click += (_, _) => RefreshExports();
        var close = MakeButton("Fermer");
        close.Click += (_, _) => Close();
        actions.Controls.Add(_import);
        actions.Controls.Add(refresh);
        actions.Controls.Add(close);
        layout.Controls.Add(actions, 0, 3);
        layout.Controls.Add(_status, 0, 4);
        AcceptButton = _import;
        CancelButton = close;

        LoadSettings();
        RefreshExports();
    }

    private static Button MakeButton(string text)
    {
        var button = new Button
        {
            Text = text,
            AutoSize = true,
            FlatStyle = FlatStyle.Flat,
            Height = 34
        };
        button.FlatAppearance.BorderColor = Color.FromArgb(80, 255, 135);
        return button;
    }

    private void ChooseOxygeneExecutable()
    {
        using var dialog = new OpenFileDialog
        {
            Title = "Choisir l'application Oxygène",
            Filter = "Oxygène (oxygovl.exe)|oxygovl.exe|Application Windows (*.exe)|*.exe",
            FileName = File.Exists(_oxygeneExecutable.Text) ? _oxygeneExecutable.Text : string.Empty,
            CheckFileExists = true
        };
        if (dialog.ShowDialog(this) != DialogResult.OK)
            return;
        _oxygeneExecutable.Text = dialog.FileName;
        try
        {
            SaveSettings();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
        {
            MessageBox.Show(this, $"Oxygène a été choisi, mais son réglage n'a pas pu être enregistré.\n{exception.Message}",
                "Réglage non enregistré", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        RefreshExports();
    }

    private void ImportSelected()
    {
        if (_exports.SelectedItem is not ExportBatch batch)
        {
            MessageBox.Show(this, "Sélectionnez un export comptable dans la liste.",
                "Aucun export sélectionné", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        var executable = File.Exists(_oxygeneExecutable.Text)
            ? _oxygeneExecutable.Text
            : OxygeneAutomation.TryFindRunningExecutable();
        if (string.IsNullOrWhiteSpace(executable))
        {
            MessageBox.Show(this, "Ouvrez Oxygène ou sélectionnez oxygovl.exe.",
                "Oxygène requis", MessageBoxButtons.OK, MessageBoxIcon.Information);
            ChooseOxygeneExecutable();
            return;
        }

        try
        {
            _import.Enabled = false;
            var csv = OxygeneTransfer.GetCsvPath(batch.DirectoryPath);
            OxygeneAutomation.Import(csv, executable);
            OxygeneTransfer.MarkProcessed(batch.DirectoryPath);
            _failedImports.Remove(batch.DirectoryPath);
            _status.Text = $"ECRIT.CSV importé : {batch}";
            RefreshExports();
            MessageBox.Show(this,
                "Le fichier ECRIT.CSV a été importé directement par Oxygène.",
                "Import terminé", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
        catch (Exception exception)
        {
            _failedImports.Add(batch.DirectoryPath);
            _status.Text = "Import impossible.";
            MessageBox.Show(this, exception.Message, "Erreur d'import Oxygène",
                MessageBoxButtons.OK, MessageBoxIcon.Error);
            RefreshExports();
        }
        finally
        {
            _import.Enabled = _exports.SelectedItem is not null
                && !_failedImports.Contains(((ExportBatch)_exports.SelectedItem!).DirectoryPath);
        }
    }

    private void RefreshExports()
    {
        try
        {
            var batches = OxygeneTransfer.FindPendingExports(AppContext.BaseDirectory);
            var retryable = batches.Where(batch => !_failedImports.Contains(batch.DirectoryPath)).ToList();
            _exports.DataSource = retryable;
            _exports.SelectedIndex = retryable.Count > 0 ? 0 : -1;
            var oxygenAvailable = File.Exists(_oxygeneExecutable.Text)
                || OxygeneAutomation.TryFindRunningExecutable() is not null;
            _import.Enabled = retryable.Count > 0 && oxygenAvailable;
            _status.Text = retryable.Count == 0
                ? _failedImports.Count == 0
                    ? "Aucun export en attente sur la clé USB."
                    : "Import arrêté après erreur. Corrigez Oxygène puis relancez ce logiciel."
                : $"{retryable.Count} export(s) en attente. Le plus récent est sélectionné.";
        }
        catch (Exception exception)
        {
            _exports.DataSource = null;
            _import.Enabled = false;
            _status.Text = exception.Message;
        }
    }

    private void LoadSettings()
    {
        if (File.Exists(SettingsPath))
        {
            try
            {
                var settings = JsonSerializer.Deserialize<ImportSettings>(File.ReadAllText(SettingsPath));
                _oxygeneExecutable.Text = settings?.OxygeneExecutable ?? string.Empty;
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or JsonException)
            {
                _status.Text = "Le réglage d'Oxygène doit être choisi à nouveau.";
            }
        }
        if (!File.Exists(_oxygeneExecutable.Text))
            _oxygeneExecutable.Text = OxygeneAutomation.TryFindRunningExecutable() ?? string.Empty;
    }

    private void SaveSettings()
    {
        File.WriteAllText(SettingsPath, JsonSerializer.Serialize(
            new ImportSettings { OxygeneExecutable = _oxygeneExecutable.Text }));
    }

    private sealed class ImportSettings
    {
        public string OxygeneExecutable { get; set; } = string.Empty;
    }
}
