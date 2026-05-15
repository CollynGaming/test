using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Forms;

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
            throw new InvalidDataException("Not a valid iNES ROM.");

        var prgBanks = data[4];
        var chrBanks = data[5];
        var flags6 = data[6];
        var flags7 = data[7];
        var mapper = (flags6 >> 4) | (flags7 & 0xF0);

        if (mapper != 0)
            throw new NotSupportedException("Only Mapper 0 (NROM) is currently supported.");

        var hasTrainer = (flags6 & 0x04) != 0;
        var offset = 16 + (hasTrainer ? 512 : 0);
        var prgSize = prgBanks * 16384;
        var chrSize = Math.Max(1, chrBanks) * 8192;

        if (data.Length < offset + prgSize + chrSize)
            throw new InvalidDataException("ROM data is truncated.");

        var prg = new byte[prgSize];
        Buffer.BlockCopy(data, offset, prg, 0, prgSize);
        offset += prgSize;

        var chr = new byte[chrSize];
        Buffer.BlockCopy(data, offset, chr, 0, chrSize);

        return new Cartridge { PrgRom = prg, ChrRom = chr, Mapper = mapper, VerticalMirroring = (flags6 & 1) != 0 };
    }
}

public sealed class NesEmulator
{
    public Cpu6502 Cpu { get; }
    public byte[] FrameBuffer { get; } = new byte[256 * 240 * 4];
    private readonly byte[] _ram = new byte[2048];
    private readonly Cartridge _cart;
    private readonly HashSet<Keys> _keys = new();

    private byte _controllerLatch;
    private byte _controllerShift;
    private bool _controllerStrobe;

    public NesEmulator(Cartridge cart)
    {
        _cart = cart;
        Cpu = new Cpu6502(Read, Write);
        Cpu.Reset();
        FillDebugFrame();
    }

    public void SetKeyDown(Keys key) => _keys.Add(key);
    public void SetKeyUp(Keys key) => _keys.Remove(key);

    public void StepFrame()
    {
        for (var i = 0; i < 29780 / 3; i++) Cpu.Step();
        FillDebugFrame();
    }

    private byte Read(ushort addr)
    {
        if (addr < 0x2000) return _ram[addr & 0x07FF];
        if (addr == 0x4016)
        {
            if (_controllerStrobe) return (byte)((ReadControllerState() & 1) | 0x40);
            var value = (byte)((_controllerShift & 1) | 0x40);
            _controllerShift >>= 1;
            _controllerShift |= 0x80;
            return value;
        }

        if (addr >= 0x8000)
        {
            var idx = addr - 0x8000;
            if (_cart.PrgRom.Length == 16384) idx %= 16384;
            return _cart.PrgRom[idx];
        }

        return 0;
    }

    private void Write(ushort addr, byte value)
    {
        if (addr < 0x2000)
        {
            _ram[addr & 0x07FF] = value;
            return;
        }

        if (addr == 0x4016)
        {
            var strobe = (value & 1) != 0;
            _controllerStrobe = strobe;
            if (strobe)
            {
                _controllerLatch = ReadControllerState();
                _controllerShift = _controllerLatch;
            }
        }
    }

    private byte ReadControllerState()
    {
        byte state = 0;
        if (_keys.Contains(Keys.N)) state |= 1 << 0; // A
        if (_keys.Contains(Keys.M)) state |= 1 << 1; // B
        if (_keys.Contains(Keys.R)) state |= 1 << 2; // Select
        if (_keys.Contains(Keys.E)) state |= 1 << 3; // Start
        if (_keys.Contains(Keys.W)) state |= 1 << 4; // Up
        if (_keys.Contains(Keys.S)) state |= 1 << 5; // Down
        if (_keys.Contains(Keys.A)) state |= 1 << 6; // Left
        if (_keys.Contains(Keys.D)) state |= 1 << 7; // Right
        return state;
    }

    private void FillDebugFrame()
    {
        for (var y = 0; y < 240; y++)
        for (var x = 0; x < 256; x++)
        {
            var i = (y * 256 + x) * 4;
            FrameBuffer[i + 0] = (byte)((x + Cpu.A) & 0xFF);
            FrameBuffer[i + 1] = (byte)((y + Cpu.X) & 0xFF);
            FrameBuffer[i + 2] = (byte)((Cpu.PC >> 8) ^ (Cpu.PC & 0xFF));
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

    private const byte C = 0x01, Z = 0x02, I = 0x04, B = 0x10, U = 0x20, V = 0x40, N = 0x80;

    public Cpu6502(Func<ushort, byte> read, Action<ushort, byte> write) { _read = read; _write = write; }

    public void Reset()
    {
        SP = 0xFD;
        P = (byte)(I | U);
        PC = Read16(0xFFFC);
        if (PC == 0) PC = 0x8000;
    }

    public void Step()
    {
        var op = _read(PC++);
        switch (op)
        {
            case 0xEA: break;
            case 0xA9: A = Imm(); SetZN(A); break;
            case 0xA5: A = _read(Zp()); SetZN(A); break;
            case 0xAD: A = _read(Abs()); SetZN(A); break;
            case 0xA2: X = Imm(); SetZN(X); break;
            case 0xA6: X = _read(Zp()); SetZN(X); break;
            case 0xAE: X = _read(Abs()); SetZN(X); break;
            case 0xA0: Y = Imm(); SetZN(Y); break;
            case 0xA4: Y = _read(Zp()); SetZN(Y); break;
            case 0xAC: Y = _read(Abs()); SetZN(Y); break;

            case 0x85: _write(Zp(), A); break;
            case 0x8D: _write(Abs(), A); break;
            case 0x86: _write(Zp(), X); break;
            case 0x8E: _write(Abs(), X); break;
            case 0x84: _write(Zp(), Y); break;
            case 0x8C: _write(Abs(), Y); break;

            case 0xAA: X = A; SetZN(X); break;
            case 0xA8: Y = A; SetZN(Y); break;
            case 0x8A: A = X; SetZN(A); break;
            case 0x98: A = Y; SetZN(A); break;
            case 0xBA: X = SP; SetZN(X); break;
            case 0x9A: SP = X; break;

            case 0xE8: X++; SetZN(X); break;
            case 0xC8: Y++; SetZN(Y); break;
            case 0xCA: X--; SetZN(X); break;
            case 0x88: Y--; SetZN(Y); break;

            case 0x18: SetFlag(C, false); break;
            case 0x38: SetFlag(C, true); break;
            case 0x58: SetFlag(I, false); break;
            case 0x78: SetFlag(I, true); break;
            case 0xB8: SetFlag(V, false); break;

            case 0x69: Adc(Imm()); break;
            case 0x65: Adc(_read(Zp())); break;
            case 0x6D: Adc(_read(Abs())); break;
            case 0xE9: Sbc(Imm()); break;

            case 0x29: A &= Imm(); SetZN(A); break;
            case 0x09: A |= Imm(); SetZN(A); break;
            case 0x49: A ^= Imm(); SetZN(A); break;

            case 0xC9: Cmp(A, Imm()); break;
            case 0xE0: Cmp(X, Imm()); break;
            case 0xC0: Cmp(Y, Imm()); break;

            case 0x4C: PC = Abs(); break;
            case 0x20: { var t = Abs(); Push((byte)((PC - 1) >> 8)); Push((byte)(PC - 1)); PC = t; break; }
            case 0x60: { var lo = Pop(); var hi = Pop(); PC = (ushort)(((hi << 8) | lo) + 1); break; }

            case 0x48: Push(A); break;
            case 0x68: A = Pop(); SetZN(A); break;
            case 0x08: Push((byte)(P | B | U)); break;
            case 0x28: P = (byte)((Pop() & ~B) | U); break;

            case 0xD0: Branch(!GetFlag(Z)); break;
            case 0xF0: Branch(GetFlag(Z)); break;
            case 0x10: Branch(!GetFlag(N)); break;
            case 0x30: Branch(GetFlag(N)); break;
            case 0x90: Branch(!GetFlag(C)); break;
            case 0xB0: Branch(GetFlag(C)); break;

            case 0x00: PC = Read16(0xFFFE); if (PC == 0) PC = 0x8000; break;
            default: break;
        }
    }

    private byte Imm() => _read(PC++);
    private byte Zp() => _read(PC++);
    private ushort Abs() { var v = Read16(PC); PC += 2; return v; }
    private ushort Read16(ushort a) => (ushort)(_read(a) | (_read((ushort)(a + 1)) << 8));
    private void Push(byte v) => _write((ushort)(0x100 + SP--), v);
    private byte Pop() => _read((ushort)(0x100 + ++SP));
    private void Branch(bool cond) { var off = unchecked((sbyte)_read(PC++)); if (cond) PC = (ushort)(PC + off); }

    private void Adc(byte value)
    {
        var carry = GetFlag(C) ? 1 : 0;
        var sum = A + value + carry;
        SetFlag(C, sum > 0xFF);
        var result = (byte)sum;
        SetFlag(V, ((A ^ result) & (value ^ result) & 0x80) != 0);
        A = result;
        SetZN(A);
    }

    private void Sbc(byte value) => Adc((byte)~value);
    private void Cmp(byte reg, byte value)
    {
        var r = reg - value;
        SetFlag(C, reg >= value);
        SetZN((byte)r);
    }

    private bool GetFlag(byte f) => (P & f) != 0;
    private void SetFlag(byte f, bool set) => P = set ? (byte)(P | f) : (byte)(P & ~f);
    private void SetZN(byte v)
    {
        SetFlag(Z, v == 0);
        SetFlag(N, (v & 0x80) != 0);
    }
}
