namespace GestionMsDos.Forms;

public class FullscreenForm : Form
{
    public FullscreenForm()
    {
        StartPosition = FormStartPosition.CenterScreen;
        WindowState = FormWindowState.Maximized;
    }
}
