import { describe, expect, it } from 'vitest';
import { crc32, crearZip, letraColumna, serialExcel } from './xlsx';

describe('xlsx', () => {
  it('calcula el CRC-32 estándar del ZIP', () => {
    expect(crc32(new TextEncoder().encode('123456789'))).toBe(0xCBF43926);
  });

  it('nombra las columnas como Excel', () => {
    expect(letraColumna(0)).toBe('A');
    expect(letraColumna(25)).toBe('Z');
    expect(letraColumna(26)).toBe('AA');
    expect(letraColumna(27)).toBe('AB');
  });

  it('convierte fechas al número de serie de Excel en hora local', () => {
    expect(serialExcel(new Date(2026, 11, 6))).toBe(46362);
    expect(serialExcel(new Date(2026, 11, 6, 12, 0))).toBe(46362.5);
  });

  it('arma un ZIP con firma, un archivo y el registro final', () => {
    const zip = crearZip([['a.txt', new TextEncoder().encode('hola')]]);
    expect(zip[0]).toBe(0x50); // P
    expect(zip[1]).toBe(0x4B); // K
    // local (30 + 5 + 4) + central (46 + 5) + fin (22)
    expect(zip.length).toBe(30 + 5 + 4 + 46 + 5 + 22);
  });
});
