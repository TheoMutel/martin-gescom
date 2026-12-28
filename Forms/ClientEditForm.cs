using GestionMsDos.Domain;

namespace GestionMsDos.Forms;

public sealed class ClientEditForm : Form
{
    private readonly Dictionary<string, TextBox> _fields = new();
    private readonly CheckBox _showPrices = new();
    private readonly ComboBox _category = new();

    public Client? Client { get; private set; }

    public ClientEditForm(Client? client = null)
    {
        Text = client is null ? "Nouveau client" : $"Modifier le client {client.Code}";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(720, 760);
        MinimumSize = new Size(600, 560);
        BackColor = Color.FromArgb(5, 14, 10);
        ForeColor = Color.FromArgb(80, 255, 135);
        Font = new Font("Consolas", 10);
        KeyPreview = true;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 16,
            AutoScroll = true,
            Padding = new Padding(16)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 175));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 15; i++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        }
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        Controls.Add(layout);

        AddField(layout, 0, "Code client *", nameof(Client.Code));
        AddField(layout, 1, "Raison sociale", nameof(Client.Name));
        AddField(layout, 2, "Adresse", nameof(Client.Address));
        AddField(layout, 3, "Code postal", nameof(Client.PostalCode));
        AddField(layout, 4, "Ville", nameof(Client.City));
        AddField(layout, 5, "SIRET", nameof(Client.Siret));
        AddField(layout, 6, "N° TVA", nameof(Client.VatNumber));
        AddField(layout, 7, "E-mail", nameof(Client.Email));
        AddField(layout, 8, "Téléphone fixe", nameof(Client.Phone));
        AddField(layout, 9, "Téléphone portable", nameof(Client.MobilePhone));
        AddField(layout, 10, "Fax", nameof(Client.Fax));
        AddField(layout, 11, "Contact", nameof(Client.Contact));
        AddField(layout, 12, "RIB / IBAN", nameof(Client.Iban));

        layout.Controls.Add(new Label
        {
            Text = "Type client",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 13);
        _category.DropDownStyle = ComboBoxStyle.DropDownList;
        _category.BackColor = Color.FromArgb(13, 24, 18);
        _category.ForeColor = ForeColor;
        _category.FlatStyle = FlatStyle.Flat;
        _category.Items.AddRange(["Non défini", "Artisan", "Particulier"]);
        _category.SelectedIndex = 0;
        layout.Controls.Add(_category, 1, 13);

        _showPrices.Text = "Afficher les prix sur les bons de livraison";
        _showPrices.AutoSize = true;
        _showPrices.Checked = true;
        layout.Controls.Add(_showPrices, 1, 14);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft
        };
        var save = MakeButton("[ENTREE] Enregistrer");
        save.Click += (_, _) => Save();
        var cancel = MakeButton("[ESC] Annuler");
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        actions.Controls.Add(save);
        actions.Controls.Add(cancel);
        layout.Controls.Add(actions, 0, 15);
        layout.SetColumnSpan(actions, 2);
        AcceptButton = save;
        CancelButton = cancel;

        KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Escape)
            {
                DialogResult = DialogResult.Cancel;
                Close();
            }
        };

        if (client is not null)
        {
            foreach (var field in _fields)
            {
                field.Value.Text = client.GetType().GetProperty(field.Key)?.GetValue(client)?.ToString() ?? string.Empty;
            }
            _fields[nameof(Client.Code)].ReadOnly = true;
            _showPrices.Checked = client.ShowPrices;
            _category.SelectedIndex = client.Category switch
            {
                ClientCategory.Artisan => 1,
                ClientCategory.Particulier => 2,
                _ => 0
            };
        }

        Shown += (_, _) => _fields[nameof(Client.Code)].Focus();
    }

    private void AddField(TableLayoutPanel layout, int row, string label, string name)
    {
        layout.Controls.Add(new Label
        {
            Text = label,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, row);

        var input = new TextBox
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(13, 24, 18),
            ForeColor = Color.FromArgb(80, 255, 135),
            BorderStyle = BorderStyle.FixedSingle,
            MaxLength = name switch
            {
                nameof(Client.Code) => Client.MaxNewCodeLength,
                nameof(Client.Siret) => 14,
                _ => 200
            }
        };
        layout.Controls.Add(input, 1, row);
        _fields[name] = input;
    }

    private void Save()
    {
        var code = _fields[nameof(Client.Code)].Text.Trim();
        var name = _fields[nameof(Client.Name)].Text.Trim();
        if (string.IsNullOrWhiteSpace(code))
        {
            MessageBox.Show(this, "Le code client est obligatoire.",
                "Saisie incomplète", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (!_fields[nameof(Client.Code)].ReadOnly && code.Length > Client.MaxNewCodeLength)
        {
            MessageBox.Show(this, $"Le code client doit comporter au maximum {Client.MaxNewCodeLength} caractères.",
                "Code client invalide", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        var email = _fields[nameof(Client.Email)].Text.Trim();

        Client = new Client
        {
            Code = code,
            Name = name,
            Address = _fields[nameof(Client.Address)].Text,
            PostalCode = _fields[nameof(Client.PostalCode)].Text,
            City = _fields[nameof(Client.City)].Text,
            Siret = _fields[nameof(Client.Siret)].Text,
            VatNumber = _fields[nameof(Client.VatNumber)].Text,
            Email = email,
            Phone = _fields[nameof(Client.Phone)].Text,
            MobilePhone = _fields[nameof(Client.MobilePhone)].Text,
            Fax = _fields[nameof(Client.Fax)].Text,
            Contact = _fields[nameof(Client.Contact)].Text,
            Iban = _fields[nameof(Client.Iban)].Text,
            ShowPrices = _showPrices.Checked,
            Category = _category.SelectedIndex switch
            {
                1 => ClientCategory.Artisan,
                2 => ClientCategory.Particulier,
                _ => ClientCategory.Unspecified
            }
        };
        DialogResult = DialogResult.OK;
        Close();
    }

    private static Button MakeButton(string text)
    {
        return new Button
        {
            Text = text,
            AutoSize = true,
            Height = 36,
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(5, 14, 10),
            ForeColor = Color.FromArgb(80, 255, 135)
        };
    }
}
