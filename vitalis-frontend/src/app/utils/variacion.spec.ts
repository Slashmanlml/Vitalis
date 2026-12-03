import { describe, it, expect } from 'vitest';
import { etiquetaPeriodo, variacion, variacionEnPuntos } from './variacion';

describe('variacion', () => {
  it('dice cuánto más o menos, con la base', () => {
    expect(variacion(28, 25)).toEqual({ texto: '12 % más que el período anterior (25)', sentido: 'sube' });
    expect(variacion(20, 25)).toEqual({ texto: '20 % menos que el período anterior (25)', sentido: 'baja' });
  });
  it('sin base no inventa un porcentaje', () => {
    expect(variacion(5, 0).sentido).toBe('sin-base');
    expect(variacion(0, 0).sentido).toBe('igual');
    expect(variacion(10, 10).sentido).toBe('igual');
  });
});

describe('variacionEnPuntos', () => {
  it('compara proporciones en puntos porcentuales', () => {
    expect(variacionEnPuntos(0.15, 0.12).texto).toBe('3 puntos más que el período anterior (12 %)');
    expect(variacionEnPuntos(0.11, 0.12).texto).toBe('1 punto menos que el período anterior (12 %)');
  });
  it('si falta un dato, lo dice', () => {
    expect(variacionEnPuntos(null, 0.1).sentido).toBe('sin-base');
  });
});

describe('etiquetaPeriodo', () => {
  it('omite el año repetido', () => {
    expect(etiquetaPeriodo('2026-11-02', '2026-11-06')).toBe('2/11 al 6/11/2026');
    expect(etiquetaPeriodo('2025-12-15', '2026-01-14')).toBe('15/12/2025 al 14/1/2026');
  });
});
