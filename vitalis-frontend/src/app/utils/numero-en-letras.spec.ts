import { describe, it, expect } from 'vitest';
import { numeroEnLetras } from './numero-en-letras';

describe('numeroEnLetras', () => {
  it('escribe las cantidades de una receta', () => {
    expect(numeroEnLetras(1)).toBe('uno');
    expect(numeroEnLetras(2)).toBe('dos');
    expect(numeroEnLetras(16)).toBe('dieciséis');
    expect(numeroEnLetras(21)).toBe('veintiuno');
    expect(numeroEnLetras(30)).toBe('treinta');
    expect(numeroEnLetras(45)).toBe('cuarenta y cinco');
    expect(numeroEnLetras(99)).toBe('noventa y nueve');
  });
  it('fuera de rango devuelve el número', () => {
    expect(numeroEnLetras(150)).toBe('150');
  });
});
