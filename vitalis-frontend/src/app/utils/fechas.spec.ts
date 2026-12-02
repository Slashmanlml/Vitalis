import { describe, it, expect } from 'vitest';
import { fechaLocalISO, esDelDiaLocal } from './fechas';

describe('fechaLocalISO', () => {
  it('arma AAAA-MM-DD con la fecha local, con ceros a la izquierda', () => {
    expect(fechaLocalISO(new Date(2026, 0, 5, 10, 0))).toBe('2026-01-05');
  });

  it('a las 23:30 locales sigue siendo el mismo día (no el de UTC)', () => {
    expect(fechaLocalISO(new Date(2026, 11, 14, 23, 30))).toBe('2026-12-14');
  });
});

describe('esDelDiaLocal', () => {
  it('reconoce un turno de hoy aunque su fecha venga en UTC', () => {
    const turno = new Date(2026, 11, 14, 20, 30);
    const ahora = new Date(2026, 11, 14, 22, 15);
    expect(esDelDiaLocal(turno.toISOString(), ahora)).toBe(true);
  });

  it('descarta un turno de otro día', () => {
    const turno = new Date(2026, 11, 15, 9, 0);
    const ahora = new Date(2026, 11, 14, 22, 15);
    expect(esDelDiaLocal(turno.toISOString(), ahora)).toBe(false);
  });
});
