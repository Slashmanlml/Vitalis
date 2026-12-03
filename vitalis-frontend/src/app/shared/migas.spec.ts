import { describe, it, expect } from 'vitest';
import { claveDePantalla, PANTALLAS } from './migas';

describe('claveDePantalla', () => {
  it('reconoce pantallas y detalles', () => {
    expect(claveDePantalla('/dashboard/pacientes')).toBe('pacientes');
    expect(claveDePantalla('/dashboard/pacientes/17')).toBe('pacientes/:id');
    expect(claveDePantalla('/dashboard/atencion/849')).toBe('atencion/:id');
    expect(claveDePantalla('/dashboard/historia-clinica?pacienteId=17')).toBe('historia-clinica');
  });
  it('el inicio no lleva migas', () => {
    expect(claveDePantalla('/dashboard')).toBeNull();
    expect(claveDePantalla('/dashboard/')).toBeNull();
  });
  it('todo detalle tiene una pantalla madre que existe', () => {
    for (const p of Object.values(PANTALLAS)) {
      if (p.madre) expect(PANTALLAS[p.madre]).toBeDefined();
    }
  });
});
