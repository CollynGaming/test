using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace NESLauncher;

public sealed class EmulatorForm : Form
{
    private readonly NesEmulator _emu;
    private readonly PictureBox _screen;
    private readonly System.Windows.Forms.Timer _timer;
    private readonly Bitmap _bitmap;

    public EmulatorForm(NesEmulator emu)
    {
        _emu = emu;
        Text = "NES Emulator";
        Width = 256 * 2 + 16;
        Height = 240 * 2 + 39;
        KeyPreview = true;

        _screen = new PictureBox { Dock = DockStyle.Fill, SizeMode = PictureBoxSizeMode.StretchImage };
        Controls.Add(_screen);

        _bitmap = new Bitmap(256, 240, PixelFormat.Format32bppArgb);
        _screen.Image = _bitmap;

        _timer = new System.Windows.Forms.Timer { Interval = 16 };
        _timer.Tick += (_, _) => TickFrame();
        _timer.Start();

        KeyDown += (_, e) => _emu.SetKeyDown(e.KeyCode);
        KeyUp += (_, e) => _emu.SetKeyUp(e.KeyCode);
    }

    private void TickFrame()
    {
        _emu.StepFrame();
        var data = _bitmap.LockBits(new Rectangle(0, 0, 256, 240), ImageLockMode.WriteOnly, PixelFormat.Format32bppArgb);
        System.Runtime.InteropServices.Marshal.Copy(_emu.FrameBuffer, 0, data.Scan0, _emu.FrameBuffer.Length);
        _bitmap.UnlockBits(data);
        _screen.Invalidate();
    }
}
