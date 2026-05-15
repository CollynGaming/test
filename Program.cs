using System;
using System.Drawing;
using System.Windows.Forms;

namespace NESLauncher;

internal static class Program
{
    [STAThread]
    private static void Main()
    {
        ApplicationConfiguration.Initialize();
        Application.Run(new MainForm());
    }
}

public sealed class MainForm : Form
{
    private readonly Button _pickRomButton;
    private readonly Label _status;

    public MainForm()
    {
        Text = "NES Emulator (from scratch)";
        Width = 520;
        Height = 180;
        MaximizeBox = false;
        MinimizeBox = false;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        StartPosition = FormStartPosition.CenterScreen;

        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill,
            RowCount = 2,
            ColumnCount = 1,
            Padding = new Padding(16)
        };
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 70));
        panel.RowStyles.Add(new RowStyle(SizeType.Percent, 30));

        _pickRomButton = new Button
        {
            Text = "Pick NES ROM",
            Dock = DockStyle.Fill,
            Font = new Font("Segoe UI", 16F, FontStyle.Bold)
        };
        _pickRomButton.Click += PickRomButtonClick;

        _status = new Label
        {
            Text = "Pick a .nes file to boot.",
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleCenter
        };

        panel.Controls.Add(_pickRomButton, 0, 0);
        panel.Controls.Add(_status, 0, 1);
        Controls.Add(panel);
    }

    private void PickRomButtonClick(object? sender, EventArgs e)
    {
        using var picker = new OpenFileDialog
        {
            Filter = "NES ROM (*.nes)|*.nes",
            Title = "Pick a .nes ROM",
            Multiselect = false,
            CheckFileExists = true
        };

        if (picker.ShowDialog(this) != DialogResult.OK)
        {
            return;
        }

        try
        {
            var rom = Cartridge.Load(picker.FileName);
            var emu = new NesEmulator(rom);
            var gameWindow = new EmulatorForm(emu);
            gameWindow.Show();
            _status.Text = $"Booted: {System.IO.Path.GetFileName(picker.FileName)}";
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, ex.Message, "ROM Error", MessageBoxButtons.OK, MessageBoxIcon.Error);
            _status.Text = "Failed to boot ROM.";
        }
    }
}
