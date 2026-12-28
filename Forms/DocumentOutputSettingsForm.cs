using System.Drawing.Text;
using GestionMsDos.Data;
using GestionMsDos.Domain;
using GestionMsDos.Services;
using PDFtoImage;
using SkiaSharp;

namespace GestionMsDos.Forms;

public sealed class DocumentOutputSettingsForm : Form
{
    private readonly DocumentOutputSettingsRepository _repository;
    private readonly DocumentOutputSettings _settings;
    private readonly PictureBox _preview = new();
    private readonly ComboBox _elements = new();
    private readonly ComboBox _type = new();
    private readonly ComboBox _font = new();
    private readonly NumericUpDown _size = new();
    private readonly CheckBox _bold = new();
    private readonly TextBox _text = new();
    private readonly ComboBox _globalFont = new();
    private readonly NumericUpDown _globalSize = new();
    private readonly Label _status = new();
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 400 };
    private readonly string _previewPath = Path.Combine(Path.GetTempPath(), $"gescom-layout-{Guid.NewGuid():N}.pdf");
    private bool _loading;
    private bool _previewValid;
    private Point? _dragStart;
    private double _dragX;
    private double _dragY;

    public DocumentOutputSettingsForm(DocumentOutputSettingsRepository repository)
    {
        _repository = repository;
        _settings = repository.Get();
        Text = "Mise en page des documents";
        StartPosition = FormStartPosition.CenterParent;
        Size = new Size(1250, 900);
        MinimumSize = new Size(850, 600);
        BackColor = Color.FromArgb(5, 14, 10);
        ForeColor = Color.FromArgb(80, 255, 135);
        Font = new Font("Consolas", 10);

        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, Padding = new Padding(10) };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 350));
        Controls.Add(root);
        _preview.Dock = DockStyle.Fill;
        _preview.BackColor = Color.DimGray;
        _preview.SizeMode = PictureBoxSizeMode.Zoom;
        _preview.Paint += PaintSelection;
        _preview.MouseDown += PreviewMouseDown;
        _preview.MouseMove += PreviewMouseMove;
        _preview.MouseUp += (_, _) => { _dragStart = null; _preview.Capture = false; };
        root.Controls.Add(_preview, 0, 0);

        var panel = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(8) };
        root.Controls.Add(panel, 1, 0);
        AddLabel(panel, "Aperçu du type de document");
        ConfigureCombo(_type);
        _type.Items.AddRange(["Facture", "Bon de livraison", "Devis", "Avoir"]);
        _type.SelectedIndex = 0;
        _type.SelectedIndexChanged += (_, _) => QueuePreview();
        panel.Controls.Add(_type);
        AddLabel(panel, "Police générale des données non personnalisées");
        ConfigureCombo(_globalFont);
        using (var fonts = new InstalledFontCollection())
            _globalFont.Items.AddRange(fonts.Families.Select(family => family.Name).OrderBy(name => name).Cast<object>().ToArray());
        var savedFont = _globalFont.Items.Cast<string>().FirstOrDefault(name =>
            string.Equals(name, _settings.FontFamily, StringComparison.OrdinalIgnoreCase));
        if (savedFont is null) { _globalFont.Items.Add(_settings.FontFamily); savedFont = _settings.FontFamily; }
        _globalFont.SelectedItem = savedFont;
        _globalFont.SelectedIndexChanged += (_, _) =>
        {
            if (_globalFont.SelectedItem is string name) { _settings.FontFamily = name; LoadElement(); QueuePreview(); }
        };
        panel.Controls.Add(_globalFont);
        AddLabel(panel, "Taille générale des données non personnalisées");
        _globalSize.Minimum = 7; _globalSize.Maximum = 16; _globalSize.DecimalPlaces = 1;
        _globalSize.Increment = 0.5m; _globalSize.Width = 110; _globalSize.Value = _settings.FontSize;
        _globalSize.ValueChanged += (_, _) => { _settings.FontSize = _globalSize.Value; LoadElement(); QueuePreview(); };
        panel.Controls.Add(_globalSize);
        AddLabel(panel, "Élément à modifier");
        ConfigureCombo(_elements);
        foreach (var item in DocumentLayout.Items) _elements.Items.Add(item);
        _elements.DisplayMember = nameof(LayoutItem.Label);
        _elements.SelectedIndexChanged += (_, _) =>
        {
            if (SelectedItem is { } item)
            {
                var index = item.Id switch { "title.invoice" => 0, "title.delivery" => 1, "title.quote" => 2, "title.credit" => 3, _ => -1 };
                if (index >= 0 && _type.SelectedIndex != index) _type.SelectedIndex = index;
            }
            LoadElement();
        };
        panel.Controls.Add(_elements);
        AddLabel(panel, "Texte fixe (les valeurs client et montants restent automatiques)");
        _text.Width = 310;
        _text.MaxLength = 500;
        _text.TextChanged += (_, _) => UpdateText();
        panel.Controls.Add(_text);
        AddLabel(panel, "Police");
        ConfigureCombo(_font);
        using (var fonts = new InstalledFontCollection())
            _font.Items.AddRange(fonts.Families.Select(family => family.Name).OrderBy(name => name).Cast<object>().ToArray());
        _font.SelectedIndexChanged += (_, _) =>
        {
            if (!_loading && SelectedItem is { } item && _font.SelectedItem is string family)
            {
                GetStyle(item).FontFamily = family;
                QueuePreview();
            }
        };
        panel.Controls.Add(_font);
        AddLabel(panel, "Taille de l'élément sélectionné (points)");
        _size.Minimum = 5;
        _size.Maximum = 36;
        _size.DecimalPlaces = 1;
        _size.Increment = 0.5m;
        _size.Width = 110;
        _size.ValueChanged += (_, _) =>
        {
            if (!_loading && SelectedItem is { } item)
            {
                GetStyle(item).FontSize = (double)_size.Value;
                QueuePreview();
            }
        };
        panel.Controls.Add(_size);
        _bold.Text = "Gras";
        _bold.AutoSize = true;
        _bold.CheckedChanged += (_, _) =>
        {
            if (!_loading && SelectedItem is { } item)
            {
                GetStyle(item).Bold = _bold.Checked;
                QueuePreview();
            }
        };
        panel.Controls.Add(_bold);
        AddLabel(panel, "Une colonne modifiée s'applique à toutes ses lignes. Une taille trop grande peut déborder.");
        AddLabel(panel, "Cliquez sur un texte dans l'aperçu, puis faites-le glisser. Les cadres restent fixes.");
        var reset = MakeButton("Réinitialiser cet élément");
        reset.Click += (_, _) => { if (SelectedItem is { } item) { _settings.Elements.Remove(item.Id); LoadElement(); QueuePreview(); } };
        panel.Controls.Add(reset);
        var resetAll = MakeButton("Réinitialiser tout le modèle");
        resetAll.Click += (_, _) =>
        {
            if (MessageBox.Show(this, "Effacer tous les réglages personnalisés du modèle ?", "Confirmation",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
            _settings.Elements.Clear();
            _settings.FontFamily = "Arial";
            _settings.FontSize = 10;
            _globalFont.SelectedItem = _globalFont.Items.Cast<string>().FirstOrDefault(name =>
                string.Equals(name, "Arial", StringComparison.OrdinalIgnoreCase));
            _globalSize.Value = 10;
            LoadElement();
            QueuePreview();
        };
        panel.Controls.Add(resetAll);
        _status.Width = 310;
        _status.Height = 65;
        panel.Controls.Add(_status);
        var save = MakeButton("Enregistrer");
        save.Click += (_, _) => Save();
        panel.Controls.Add(save);
        var cancel = MakeButton("Annuler");
        cancel.Click += (_, _) => { DialogResult = DialogResult.Cancel; Close(); };
        panel.Controls.Add(cancel);
        CancelButton = cancel;
        _timer.Tick += (_, _) => { _timer.Stop(); RenderPreview(); };
        _elements.SelectedIndex = 0;
        RenderPreview();
    }

    private LayoutItem? SelectedItem => _elements.SelectedItem as LayoutItem;
    private static void ConfigureCombo(ComboBox combo)
    {
        combo.Width = 310;
        combo.DropDownStyle = ComboBoxStyle.DropDownList;
    }
    private static void AddLabel(Control panel, string text) => panel.Controls.Add(new Label
    {
        Text = text, AutoSize = false, Width = 310,
        Height = Math.Max(25, TextRenderer.MeasureText(text, panel.Font, new Size(310, 0),
            TextFormatFlags.WordBreak).Height + 4)
    });
    private static Button MakeButton(string text) => new() { Text = text, AutoSize = true, Height = 34 };

    private void LoadElement()
    {
        if (SelectedItem is not { } item) return;
        _loading = true;
        var style = DocumentLayout.Style(_settings, item.Id);
        _text.Enabled = item.EditableText;
        _text.Text = item.EditableText ? style?.Text ?? item.Text ?? "" : "Valeur automatique";
        var dynamicText = item.Text is null || item.Id.StartsWith("title.") || item.Id.StartsWith("fee.") || item.Id is "number" or "date";
        var family = style?.FontFamily ?? (dynamicText ? _settings.FontFamily : item.Font);
        var actual = _font.Items.Cast<string>().FirstOrDefault(name => string.Equals(name, family, StringComparison.OrdinalIgnoreCase));
        if (actual is null)
        {
            _font.Items.Add(family);
            actual = family;
        }
        _font.SelectedItem = actual;
        var baseSize = (double)_settings.FontSize;
        var defaultSize = item.Id switch
        {
            var id when id.StartsWith("title.") => Math.Clamp(baseSize + 2, 11, 16),
            "number" or "date" => Math.Clamp(baseSize, 9, 14),
            var id when id.StartsWith("client.") => Math.Min(14, baseSize),
            var id when id.StartsWith("info.value.") => Math.Min(10, baseSize),
            "total.value.4" => Math.Max(9, baseSize),
            var id when id.StartsWith("total.value.") => Math.Max(7, baseSize - 2),
            _ => dynamicText ? baseSize : item.Size
        };
        _size.Value = (decimal)(style?.FontSize ?? defaultSize);
        _bold.Checked = style?.Bold ?? item.Bold;
        _loading = false;
        _preview.Invalidate();
    }

    private void UpdateText()
    {
        if (_loading || SelectedItem is not { EditableText: true } item) return;
        GetStyle(item).Text = _text.Text;
        QueuePreview();
    }

    private DocumentTextStyle GetStyle(LayoutItem item)
    {
        if (!_settings.Elements.TryGetValue(item.Id, out var style))
            _settings.Elements[item.Id] = style = new DocumentTextStyle();
        return style;
    }

    private void QueuePreview()
    {
        _previewValid = false;
        _timer.Stop();
        _timer.Start();
        _preview.Invalidate();
    }

    private CommercialDocument Example()
    {
        var type = _type.SelectedIndex switch
        {
            1 => CommercialDocumentType.DeliveryNote,
            2 => CommercialDocumentType.Quote,
            3 => CommercialDocumentType.CreditNote,
            _ => CommercialDocumentType.Invoice
        };
        return new CommercialDocument
        {
            Type = type, Number = "FA-00001", Date = DateTime.Today,
            Client = new Client { Name = "CLIENT EXEMPLE", Address = "1 rue de l'exemple",
                PostalCode = "31000", City = "TOULOUSE", Code = "CLIENT01",
                Siret = "12345678901234", VatNumber = "FR12345678901" },
            Lines = [new CommercialDocumentLine { ArticleCode = "ART001", Designation = "Exemple d'article",
                Quantity = 2, UnitPriceHt = 10, VatRate = 20 }],
            BillingFeeHt = 5,
            PaymentTerms = "Paiement à réception"
        };
    }

    private void RenderPreview()
    {
        try
        {
            CommercialDocumentPdfGenerator.SaveSingle(Example(), _previewPath, _settings);
            using var stream = File.OpenRead(_previewPath);
            using var page = Conversion.ToImages(stream, [0], options: new RenderOptions(Dpi: 144)).Single();
            using var png = page.Encode(SKEncodedImageFormat.Png, 100)
                ?? throw new InvalidOperationException("Impossible de convertir l'aperçu.");
            using var imageStream = new MemoryStream(png.ToArray());
            using var image = Image.FromStream(imageStream);
            var old = _preview.Image;
            _preview.Image = new Bitmap(image);
            old?.Dispose();
            _previewValid = true;
            _status.Text = "Aperçu actualisé. Les réglages s'appliquent à tous les documents.";
        }
        catch (Exception exception)
        {
            _previewValid = false;
            _status.Text = $"Erreur d'aperçu : {exception.Message}";
        }
    }

    private RectangleF PageBounds()
    {
        var scale = Math.Min(_preview.ClientSize.Width / DocumentLayout.PageWidth,
            _preview.ClientSize.Height / DocumentLayout.PageHeight);
        var width = (float)(DocumentLayout.PageWidth * scale);
        var height = (float)(DocumentLayout.PageHeight * scale);
        return new RectangleF((_preview.ClientSize.Width - width) / 2, (_preview.ClientSize.Height - height) / 2, width, height);
    }

    private RectangleF ItemBounds(LayoutItem item)
    {
        var page = PageBounds();
        var scale = page.Width / DocumentLayout.PageWidth;
        var style = DocumentLayout.Style(_settings, item.Id);
        var y = item.Id == "date" && _type.SelectedIndex != 0 ? 243 : item.Y;
        if (item.Id.StartsWith("fee."))
        {
            y = 418 + CommercialDocumentPdfGenerator.GetRowHeight(_settings);
        }
        return new RectangleF((float)(page.X + (item.X + (style?.OffsetX ?? 0)) * scale),
            (float)(page.Y + (y + (style?.OffsetY ?? 0)) * scale),
            (float)(item.Width * scale), (float)(item.Height * scale));
    }

    private void PaintSelection(object? sender, PaintEventArgs e)
    {
        if (_preview.Image is null || SelectedItem is not { } item) return;
        using var pen = new Pen(Color.Red, 2);
        e.Graphics.DrawRectangle(pen, Rectangle.Round(ItemBounds(item)));
    }

    private void PreviewMouseDown(object? sender, MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || _preview.Image is null) return;
        var activeTitle = _type.SelectedIndex switch { 1 => "title.delivery", 2 => "title.quote", 3 => "title.credit", _ => "title.invoice" };
        var hit = DocumentLayout.Items.LastOrDefault(item =>
            (!item.Id.StartsWith("title.") || item.Id == activeTitle)
            && (item.Id != "number" || _type.SelectedIndex != 0)
            && ItemBounds(item).Contains(e.Location));
        if (hit is null) return;
        _elements.SelectedItem = hit;
        var style = GetStyle(hit);
        _dragStart = e.Location;
        _dragX = style.OffsetX;
        _dragY = style.OffsetY;
        _preview.Capture = true;
    }

    private void PreviewMouseMove(object? sender, MouseEventArgs e)
    {
        if (_dragStart is not Point start || SelectedItem is not { } item) return;
        var scale = PageBounds().Width / DocumentLayout.PageWidth;
        if (scale <= 0) return;
        var style = GetStyle(item);
        style.OffsetX = Math.Clamp(_dragX + (e.X - start.X) / scale, -item.X, DocumentLayout.PageWidth - item.X - item.Width);
        style.OffsetY = Math.Clamp(_dragY + (e.Y - start.Y) / scale, -item.Y, DocumentLayout.PageHeight - item.Y - item.Height);
        QueuePreview();
    }

    private void Save()
    {
        _timer.Stop();
        RenderPreview();
        if (!_previewValid)
        {
            MessageBox.Show(this, _status.Text, "Réglages invalides", MessageBoxButtons.OK, MessageBoxIcon.Error);
            return;
        }
        try
        {
            _repository.Save(_settings);
            DialogResult = DialogResult.OK;
            Close();
        }
        catch (Exception exception)
        {
            MessageBox.Show(this, $"Impossible d'enregistrer les paramètres.\n{exception.Message}",
                "Erreur d'enregistrement", MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _timer.Dispose();
            _preview.Image?.Dispose();
            if (File.Exists(_previewPath))
            {
                try { File.Delete(_previewPath); }
                catch (IOException exception) { MessageBox.Show(this, $"Impossible de supprimer l'aperçu temporaire : {exception.Message}"); }
                catch (UnauthorizedAccessException exception) { MessageBox.Show(this, $"Impossible de supprimer l'aperçu temporaire : {exception.Message}"); }
            }
        }
        base.Dispose(disposing);
    }
}
