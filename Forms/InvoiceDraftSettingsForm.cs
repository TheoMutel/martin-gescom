using GestionMsDos.Domain;

namespace GestionMsDos.Forms;

public sealed class InvoiceDraftSettingsForm : Form
{
    private readonly DateTimePicker _date = new();
    private readonly TextBox _paymentTerms = new();
    private readonly NumericUpDown _billingFee = new();
    private readonly NumericUpDown _vatRate = new();

    public DateTime InvoiceDate => _date.Value.Date;
    public string PaymentTerms => _paymentTerms.Text.Trim();
    public decimal BillingFeeHt => _billingFee.Value;
    public decimal FeeVatRate => _vatRate.Value;

    public InvoiceDraftSettingsForm(CommercialDocument invoice)
    {
        if (invoice.Type != CommercialDocumentType.Invoice || invoice.IsValidated)
        {
            throw new ArgumentException("La fenêtre nécessite une facture brouillon.", nameof(invoice));
        }

        Text = $"Paramètres de la facture brouillon {invoice.Number}";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(720, 350);
        MinimumSize = new Size(620, 300);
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
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 220));
        layout.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (var i = 0; i < 4; i++)
        {
            layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        }
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        Controls.Add(layout);

        AddLabel(layout, 0, "Date de facture");
        _date.Format = DateTimePickerFormat.Short;
        _date.Dock = DockStyle.Left;
        _date.Width = 180;
        _date.Value = invoice.Date;
        layout.Controls.Add(_date, 1, 0);

        AddLabel(layout, 1, "Conditions de paiement");
        _paymentTerms.Dock = DockStyle.Fill;
        _paymentTerms.MaxLength = 200;
        ConfigureTextBox(_paymentTerms);
        _paymentTerms.Text = invoice.PaymentTerms;
        layout.Controls.Add(_paymentTerms, 1, 1);

        AddLabel(layout, 2, "Frais de facturation HT (€)");
        ConfigureNumber(_billingFee, 2, 0, 999999999);
        _billingFee.Value = Math.Clamp(invoice.BillingFeeHt, _billingFee.Minimum, _billingFee.Maximum);
        layout.Controls.Add(_billingFee, 1, 2);

        AddLabel(layout, 3, "TVA sur les frais (%)");
        ConfigureNumber(_vatRate, 2, 0, 100);
        _vatRate.Value = Math.Clamp(invoice.FeeVatRate, _vatRate.Minimum, _vatRate.Maximum);
        layout.Controls.Add(_vatRate, 1, 3);

        var actions = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill,
            FlowDirection = FlowDirection.RightToLeft
        };
        var save = MakeButton("[ENTREE] Enregistrer");
        save.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        var cancel = MakeButton("[ESC] Annuler");
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        actions.Controls.Add(save);
        actions.Controls.Add(cancel);
        layout.Controls.Add(actions, 0, 4);
        layout.SetColumnSpan(actions, 2);
        AcceptButton = save;
        CancelButton = cancel;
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

    private static void ConfigureTextBox(TextBox input)
    {
        input.BackColor = Color.FromArgb(13, 24, 18);
        input.ForeColor = Color.FromArgb(80, 255, 135);
        input.BorderStyle = BorderStyle.FixedSingle;
    }

    private static void ConfigureNumber(
        NumericUpDown input,
        int decimalPlaces,
        decimal minimum,
        decimal maximum)
    {
        input.Dock = DockStyle.Left;
        input.Width = 200;
        input.DecimalPlaces = decimalPlaces;
        input.Minimum = minimum;
        input.Maximum = maximum;
        input.ThousandsSeparator = true;
        input.BackColor = Color.FromArgb(13, 24, 18);
        input.ForeColor = Color.FromArgb(80, 255, 135);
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
