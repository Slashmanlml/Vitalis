import { describe, it, expect } from 'vitest';
import { ACCESOS, pantallaDeRuta, rolPuedeVer } from './accesos';

describe('accesos por rol', () => {
  it('la historia clínica y las recetas son solo del médico', () => {
    expect(rolPuedeVer('Medico', 'historia-clinica')).toBe(true);
    expect(rolPuedeVer('Recepcionista', 'prescripciones')).toBe(false);
    expect(rolPuedeVer('Administrador', 'historia-clinica')).toBe(false);
    expect(rolPuedeVer('Facturacion', 'historia-clinica')).toBe(false);
  });

  it('la administración económica es de administración y facturación', () => {
    for (const p of ['facturacion', 'liquidaciones', 'prestaciones'] as const) {
      expect(ACCESOS[p].sort()).toEqual(['Administrador', 'Facturacion']);
    }
  });

  it('un paciente no ve ninguna pantalla del panel', () => {
    expect(Object.keys(ACCESOS).some(p => rolPuedeVer('Paciente', p as keyof typeof ACCESOS))).toBe(false);
  });

  it('traduce la ruta a su pantalla', () => {
    expect(pantallaDeRuta('pacientes/:id')).toBe('pacientes');
    expect(pantallaDeRuta('')).toBe('inicio');
    expect(pantallaDeRuta('mails-simulados')).toBeNull();
  });
  it('el médico no ve catálogos administrativos ni facturación', () => {
    for (const p of ['obras-sociales', 'especialidades', 'facturacion', 'usuarios', 'auditorias'] as const) {
      expect(rolPuedeVer('Medico', p)).toBe(false);
    }
    expect(rolPuedeVer('Medico', 'historia-clinica')).toBe(true);
  });
  it('facturación ve reportes (solo finanzas) y el médico no ve notificaciones', () => {
    expect(rolPuedeVer('Facturacion', 'reportes')).toBe(true);
    expect(rolPuedeVer('Recepcionista', 'reportes')).toBe(false);
    expect(rolPuedeVer('Medico', 'notificaciones')).toBe(false);
  });
});
