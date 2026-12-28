using GestionMsDos.Domain;

namespace GestionMsDos.Forms;

public sealed class InvoiceFromDeliveryForm : FullscreenForm
{
    private readonly DateTimePicker _date = new();
    private readonly TextBox _paymentTerms = new();

    public DateTime InvoiceDate => _date.Value.Date;
    public string PaymentTerms => _paymentTerms.Text.Trim();

    public InvoiceFromDeliveryForm(IReadOnlyCollection<CommercialDocumentSummary> deliveryNotes)
    {
        Text = "Créer une facture à partir des bons de livraison";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(780, 430);
        MinimumSize = new Size(650, 360);
        BackColor = Color.FromArgb(5, 14, 10);
        ForeColor = Color.FromArgb(80, 255, 135);
        Font = new Font("Consolas", 10);

        var layout = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            ColumnCount = 1,
            RowCount = 4,
            Padding = new Padding(18)
        };
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 42));
        layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));
        layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 50));
        Controls.Add(layout);

        layout.Controls.Add(new Label
        {
            Text = $"CLIENT : {deliveryNotes.FirstOrDefault()?.ClientName ?? string.Empty}",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft
        }, 0, 0);

        var list = new ListBox
        {
            Dock = DockStyle.Fill,
            BackColor = Color.FromArgb(13, 24, 18),
            ForeColor = ForeColor,
            BorderStyle = BorderStyle.FixedSingle
        };
        foreach (var delivery in deliveryNotes)
        {
            list.Items.Add($"{delivery.Number}  |  {delivery.Date:d}  |  {delivery.TotalHt:N2} € HT");
        }
        layout.Controls.Add(list, 0, 1);

        var details = new FlowLayoutPanel { Dock = DockStyle.Fill, WrapContents = false };
        details.Controls.Add(new Label { Text = "DATE FACTURE", AutoSize = true, Padding = new Padding(0, 9, 8, 0) });
        _date.Format = DateTimePickerFormat.Short;
        _date.Width = 140;
        details.Controls.Add(_date);
        details.Controls.Add(new Label { Text = "   CONDITIONS DE PAIEMENT", AutoSize = true, Padding = new Padding(0, 9, 8, 0) });
        _paymentTerms.Width = 270;
        _paymentTerms.BackColor = Color.FromArgb(13, 24, 18);
        _paymentTerms.ForeColor = ForeColor;
        _paymentTerms.BorderStyle = BorderStyle.FixedSingle;
        details.Controls.Add(_paymentTerms);
        layout.Controls.Add(details, 0, 2);

        var actions = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.RightToLeft };
        var create = MakeButton("[ENTREE] Créer la facture");
        create.Click += (_, _) => { DialogResult = DialogResult.OK; Close(); };
        var cancel = MakeButton("[ESC] Annuler");
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        actions.Controls.Add(create);
        actions.Controls.Add(cancel);
        layout.Controls.Add(actions, 0, 3);
        AcceptButton = create;
        CancelButton = cancel;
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
