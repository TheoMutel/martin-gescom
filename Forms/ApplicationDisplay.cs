namespace GestionMsDos.Forms;

internal static class ApplicationDisplay
{
    public static int? FontSize { get; set; }

    public static void Apply(Form form, params Control[] controls)
    {
        if (FontSize is not int size)
            return;

        var fonts = new List<Font>();
        foreach (var control in controls)
        {
            var font = new Font(control.Font.FontFamily, size, control.Font.Style, GraphicsUnit.Point);
            fonts.Add(font);
            control.Font = font;
            if (control is DataGridView grid)
            {
                grid.ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
                grid.AutoSizeRowsMode = DataGridViewAutoSizeRowsMode.DisplayedCells;
                grid.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.DisplayedCells;
            }
        }
        form.Disposed += (_, _) =>
        {
            foreach (var font in fonts)
                font.Dispose();
        };
    }
}
