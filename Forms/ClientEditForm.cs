using GestionMsDos.Domain;

namespace GestionMsDos.Forms;

public sealed class ClientEditForm : Form
{
    private readonly Dictionary<string, TextBox> _fields = new();
    private readonly CheckBox _showPrices = new();

    public Client? Client { get; private set; }

    public ClientEditForm(Client? client = null)
    {
        Text = client is null ? "Nouveau client" : $"Modifier le client {client.Code}";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(720, 690);
        MinimumSize = new Size(600, 560);
        BackColor = Color.FromArgb(5, 14, 10);
        ForeColor = Color.FromArgb(80, 255, 135);
        Font = new Font("Consolas", 10);
        KeyPreview = true;

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 2,
            RowCount = 14,
            AutoScroll = true,
            Padding = new Padding(16)
        };
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 175));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 13; i++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        }
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);

        AddField(layout, 0, "Code client *", nameof(Client.Code));
        AddField(layout, 1, "Raison sociale *", nameof(Client.Name));
        AddField(layout, 2, "Adresse *", nameof(Client.Address));
        AddField(layout, 3, "Code postal *", nameof(Client.PostalCode));
        AddField(layout, 4, "Ville *", nameof(Client.City));
        AddField(layout, 5, "SIRET *", nameof(Client.Siret));
        AddField(layout, 6, "E-mail *", nameof(Client.Email));
        AddField(layout, 7, "Téléphone fixe *", nameof(Client.Phone));
        AddField(layout, 8, "Téléphone portable *", nameof(Client.MobilePhone));
        AddField(layout, 9, "Fax", nameof(Client.Fax));
        AddField(layout, 10, "Contact", nameof(Client.Contact));
        AddField(layout, 11, "RIB / IBAN *", nameof(Client.Iban));

        _showPrices.Text = "Afficher les prix sur les bons de livraison";
        _showPrices.AutoSize = true;
        _showPrices.Checked = true;
        layout.Controls.Add(_showPrices, 1, 12);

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
        layout.Controls.Add(actions, 0, 13);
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
                nameof(Client.Code) => 20,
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
        var requiredFields = new[]
        {
            (nameof(Client.Name), "La raison sociale"),
            (nameof(Client.Address), "L'adresse"),
            (nameof(Client.PostalCode), "Le code postal"),
            (nameof(Client.City), "La ville"),
            (nameof(Client.Siret), "Le SIRET"),
            (nameof(Client.Email), "L'e-mail"),
            (nameof(Client.Phone), "Le téléphone fixe"),
            (nameof(Client.MobilePhone), "Le téléphone portable"),
            (nameof(Client.Iban), "Le RIB / IBAN")
        };
        var missingField = requiredFields.FirstOrDefault(field =>
            string.IsNullOrWhiteSpace(_fields[field.Item1].Text));
        if (string.IsNullOrWhiteSpace(code))
        {
            MessageBox.Show(this, "Le code client est obligatoire.",
                "Saisie incomplète", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (code.Length > 20 || code.Any(character => !char.IsLetterOrDigit(character)))
        {
            MessageBox.Show(this, "Le code client doit contenir au plus 20 lettres ou chiffres.",
                "Code client invalide", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        if (missingField != default)
        {
            MessageBox.Show(this, $"{missingField.Item2} est obligatoire.",
                "Saisie incomplète", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _fields[missingField.Item1].Focus();
            return;
        }

        var email = _fields[nameof(Client.Email)].Text.Trim();
        try
        {
            var address = new System.Net.Mail.MailAddress(email);
            if (!string.Equals(address.Address, email, StringComparison.OrdinalIgnoreCase))
            {
                throw new FormatException();
            }
        }
        catch (FormatException)
        {
            MessageBox.Show(this, "Saisissez une adresse e-mail valide.",
                "E-mail invalide", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _fields[nameof(Client.Email)].Focus();
            return;
        }

        Client = new Client
        {
            Code = code,
            Name = name,
            Address = _fields[nameof(Client.Address)].Text,
            PostalCode = _fields[nameof(Client.PostalCode)].Text,
            City = _fields[nameof(Client.City)].Text,
            Siret = _fields[nameof(Client.Siret)].Text,
            Email = email,
            Phone = _fields[nameof(Client.Phone)].Text,
            MobilePhone = _fields[nameof(Client.MobilePhone)].Text,
            Fax = _fields[nameof(Client.Fax)].Text,
            Contact = _fields[nameof(Client.Contact)].Text,
            Iban = _fields[nameof(Client.Iban)].Text,
            ShowPrices = _showPrices.Checked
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
