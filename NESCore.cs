using System;
using System.Collections.Generic;
using System.IO;

namespace NESLauncher;

public sealed class Cartridge
{
    public required byte[] PrgRom { get; init; }
    public required byte[] ChrRom { get; init; }
    public required int Mapper { get; init; }
    public required bool VerticalMirroring { get; init; }

    public static Cartridge Load(string path)
    {
        var data = File.ReadAllBytes(path);
        if (data.Length < 16 || data[0] != 'N' || data[1] != 'E' || data[2] != 'S' || data[3] != 0x1A)
        {
            throw new InvalidDataException("Not a valid iNES ROM.");
        }

        var prgBanks = data[4];
        var chrBanks = data[5];
        var flags6 = data[6];
        var flags7 = data[7];
        var mapper = (flags6 >> 4) | (flags7 & 0xF0);

        if (mapper != 0)
        {
            throw new NotSupportedException("This from-scratch emulator currently supports only Mapper 0 (NROM).");
        }

        var hasTrainer = (flags6 & 0x04) != 0;
        var offset = 16 + (hasTrainer ? 512 : 0);
        var prgSize = prgBanks * 16384;
        var chrSize = Math.Max(1, chrBanks) * 8192;

        if (data.Length < offset + prgSize + chrSize)
        {
            throw new InvalidDataException("ROM data is truncated.");
        }

        var prg = new byte[prgSize];
        Buffer.BlockCopy(data, offset, prg, 0, prgSize);
        offset += prgSize;

        var chr = new byte[chrSize];
        Buffer.BlockCopy(data, offset, chr, 0, chrSize);

        return new Cartridge
        {
            PrgRom = prg,
            ChrRom = chr,
            Mapper = mapper,
            VerticalMirroring = (flags6 & 1) != 0
        };
    }
}

public sealed class NesEmulator
{
    public Cpu6502 Cpu { get; }
    public byte[] FrameBuffer { get; } = new byte[256 * 240 * 4];
    private readonly byte[] _ram = new byte[2048];
    private readonly Cartridge _cart;
    private readonly HashSet<Keys> _keys = new();

    public NesEmulator(Cartridge cart)
    {
        _cart = cart;
        Cpu = new Cpu6502(Read, Write);
        Cpu.Reset();
        FillPlaceholderFrame();
    }

    public void SetKeyDown(Keys key) => _keys.Add(key);
    public void SetKeyUp(Keys key) => _keys.Remove(key);

    public void StepFrame()
    {
        for (var i = 0; i < 5000; i++) Cpu.Step();
        FillPlaceholderFrame();
    }

    private byte Read(ushort address)
    {
        if (address < 0x2000) return _ram[address % 0x0800];
        if (address >= 0x8000)
        {
            var idx = address - 0x8000;
            if (_cart.PrgRom.Length == 16384) idx %= 16384;
            return _cart.PrgRom[idx];
        }

        if (address == 0x4016)
        {
            return (byte)(ReadController() & 1);
        }

        return 0;
    }

    private void Write(ushort address, byte value)
    {
        if (address < 0x2000) _ram[address % 0x0800] = value;
    }

    private int ReadController()
    {
        int state = 0;
        if (_keys.Contains(Keys.D)) state |= 1 << 0;
        if (_keys.Contains(Keys.A)) state |= 1 << 1;
        if (_keys.Contains(Keys.S)) state |= 1 << 2;
        if (_keys.Contains(Keys.W)) state |= 1 << 3;
        if (_keys.Contains(Keys.N)) state |= 1 << 4; // A
        if (_keys.Contains(Keys.M)) state |= 1 << 5; // B
        if (_keys.Contains(Keys.R)) state |= 1 << 6; // Select
        if (_keys.Contains(Keys.E)) state |= 1 << 7; // Start
        return state;
    }

    private void FillPlaceholderFrame()
    {
        for (var y = 0; y < 240; y++)
        for (var x = 0; x < 256; x++)
        {
            var i = (y * 256 + x) * 4;
            FrameBuffer[i + 0] = (byte)((x + Cpu.A) & 0xFF);
            FrameBuffer[i + 1] = (byte)((y + Cpu.X) & 0xFF);
            FrameBuffer[i + 2] = (byte)(Cpu.PC & 0xFF);
            FrameBuffer[i + 3] = 0xFF;
        }
    }
}

public sealed class Cpu6502
{
    private readonly Func<ushort, byte> _read;
    private readonly Action<ushort, byte> _write;
    public byte A, X, Y, SP;
    public ushort PC;
    private byte P;

    public Cpu6502(Func<ushort, byte> read, Action<ushort, byte> write)
    {
        _read = read;
        _write = write;
    }

    public void Reset()
    {
        SP = 0xFD;
        P = 0x24;
        PC = (ushort)(_read(0xFFFC) | (_read(0xFFFD) << 8));
        if (PC == 0) PC = 0x8000;
    }

    public void Step()
    {
        var op = _read(PC++);
        switch (op)
        {
            case 0xEA: break; // NOP
            case 0xA9: A = _read(PC++); SetZN(A); break; // LDA #
            case 0xA2: X = _read(PC++); SetZN(X); break; // LDX #
            case 0xA0: Y = _read(PC++); SetZN(Y); break; // LDY #
            case 0x8D: { var addr = Read16(PC); PC += 2; _write(addr, A); break; } // STA abs
            case 0x8E: { var addr = Read16(PC); PC += 2; _write(addr, X); break; } // STX abs
            case 0x8C: { var addr = Read16(PC); PC += 2; _write(addr, Y); break; } // STY abs
            case 0xE8: X++; SetZN(X); break; // INX
            case 0xC8: Y++; SetZN(Y); break; // INY
            case 0x4C: { var addr = Read16(PC); PC = addr; break; } // JMP abs
            case 0x20: // JSR
                {
                    var target = Read16(PC);
                    PC += 2;
                    Push((byte)((PC - 1) >> 8));
                    Push((byte)(PC - 1));
                    PC = target;
                    break;
                }
            case 0x60: // RTS
                {
                    var lo = Pop();
                    var hi = Pop();
                    PC = (ushort)(((hi << 8) | lo) + 1);
                    break;
                }
            case 0xD0: Branch(!GetZ()); break; // BNE
            case 0xF0: Branch(GetZ()); break; // BEQ
            case 0x00: PC = 0x8000; break; // BRK fallback
            default:
                // Unimplemented opcode fallback keeps emulator running.
                break;
        }
    }

    private ushort Read16(ushort addr) => (ushort)(_read(addr) | (_read((ushort)(addr + 1)) << 8));
    private void Push(byte value) => _write((ushort)(0x0100 + SP--), value);
    private byte Pop() => _read((ushort)(0x0100 + ++SP));
    private void SetZN(byte value)
    {
        if (value == 0) P |= 0x02; else P &= 0xFD;
        if ((value & 0x80) != 0) P |= 0x80; else P &= 0x7F;
    }
    private bool GetZ() => (P & 0x02) != 0;
    private void Branch(bool condition)
    {
        var offset = unchecked((sbyte)_read(PC++));
        if (condition) PC = (ushort)(PC + offset);
    }
}
