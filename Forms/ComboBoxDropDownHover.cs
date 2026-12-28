using System.ComponentModel;
using System.Runtime.InteropServices;

namespace GestionMsDos.Forms;

internal sealed class ComboBoxDropDownHover : NativeWindow
{
    private readonly ComboBox _combo;
    private readonly Action<int> _onHover;

    public ComboBoxDropDownHover(ComboBox combo, Action<int> onHover)
    {
        _combo = combo;
        _onHover = onHover;
        combo.DropDown += (_, _) => Attach();
        combo.DropDownClosed += (_, _) => Detach();
        combo.HandleDestroyed += (_, _) => Detach();
    }

    private void Attach()
    {
        Detach();
        var info = new ComboBoxInfo { Size = Marshal.SizeOf<ComboBoxInfo>() };
        if (!GetComboBoxInfo(_combo.Handle, ref info) || info.List == IntPtr.Zero)
            throw new Win32Exception(Marshal.GetLastWin32Error(), "Impossible d'accéder à la liste des articles.");
        AssignHandle(info.List);
    }

    private void Detach()
    {
        if (Handle != IntPtr.Zero)
            ReleaseHandle();
    }

    protected override void WndProc(ref Message message)
    {
        if (message.Msg == 0x0200)
        {
            var result = unchecked((int)SendMessage(Handle, 0x01A9, IntPtr.Zero, message.LParam).ToInt64());
            if ((result & 0xFFFF0000) == 0)
                _onHover(result & 0xFFFF);
        }
        base.WndProc(ref message);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct ComboBoxInfo
    {
        public int Size;
        public Rectangle Item;
        public Rectangle Button;
        public int ButtonState;
        public IntPtr Combo;
        public IntPtr Edit;
        public IntPtr List;
    }

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetComboBoxInfo(IntPtr combo, ref ComboBoxInfo info);

    [DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
}
