# Simple From-Scratch NES Emulator (Windows)

This project now contains a **from-scratch emulator implementation** in C# instead of launching Mesen.

## UI

- One button: **Pick NES ROM**
- Choose a `.nes` file, then emulator window opens and boots.

## Controls

- D-Pad: `W A S D`
- Start: `E`
- Select: `R`
- A: `N`
- B: `M`

## Important current scope

This is a clean-room implementation and currently supports:
- iNES parsing
- Mapper 0 (NROM) loading
- Expanded 6502 CPU subset (loads/stores, branches, stack ops, ADC/SBC, compare, transfers)
- Input mapping with NES-style controller latch/shift behavior and emulator loop

It does **not yet implement full NES compatibility** (full CPU opcode set, PPU/APU accuracy, mappers beyond NROM), so not all commercial ROMs will run correctly yet.

## Build

```bash
dotnet run
```
