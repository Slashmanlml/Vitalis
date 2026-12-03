import { describe, it, expect } from 'vitest';
import { cambiosLegibles, etiquetaCampo, formatearValor, nombreUsuario } from './auditoria';

describe('etiquetaCampo', () => {
  it('usa la etiqueta conocida', () => {
    expect(etiquetaCampo('ObraSocialId')).toBe('Obra social (N.º)');
    expect(etiquetaCampo('FechaHora')).toBe('Fecha y hora');
  });
  it('separa las palabras de un campo desconocido', () => {
    expect(etiquetaCampo('MotivoDeConsulta')).toBe('Motivo de consulta');
  });
});

describe('formatearValor', () => {
  it('vacíos como guion, booleanos en castellano', () => {
    expect(formatearValor(null)).toBe('—');
    expect(formatearValor('')).toBe('—');
    expect(formatearValor(true)).toBe('Sí');
    expect(formatearValor(false)).toBe('No');
  });
  it('fechas ISO como dd/MM/aaaa HH:mm', () => {
    expect(formatearValor('2026-12-14T12:30:00')).toMatch(/^\d{2}\/12\/2026 \d{2}:30$/);
  });
  it('números y textos tal cual', () => {
    expect(formatearValor(1262)).toBe('1262');
    expect(formatearValor('Confirmado')).toBe('Confirmado');
  });
});

describe('cambiosLegibles', () => {
  it('en una modificación muestra solo lo que cambió, con antes y después', () => {
    const c = cambiosLegibles('MODIFICAR', '{"Estado":"Solicitado","Activo":true}', '{"Estado":"Confirmado","Activo":true}');
    expect(c).toEqual([{ campo: 'Estado', etiqueta: 'Estado', antes: 'Solicitado', despues: 'Confirmado' }]);
  });
  it('en un alta omite los campos vacíos', () => {
    const c = cambiosLegibles('CREAR', null, '{"Id":5,"Observaciones":null,"Estado":"Solicitado"}');
    expect(c.map(x => x.campo)).toEqual(['Id', 'Estado']);
  });
  it('en una baja muestra lo que tenía', () => {
    const c = cambiosLegibles('ELIMINAR', '{"Nombre":"OSDE"}', null);
    expect(c[0]).toMatchObject({ etiqueta: 'Nombre', antes: 'OSDE', despues: '—' });
  });
  it('no se rompe con JSON inválido y oculta sellos técnicos', () => {
    expect(cambiosLegibles('CREAR', null, 'texto suelto')[0].despues).toBe('texto suelto');
    expect(cambiosLegibles('CREAR', null, '{"ConcurrencyStamp":"x"}')).toEqual([]);
  });
});

describe('nombreUsuario', () => {
  it('lo automático se dice como tal', () => {
    expect(nombreUsuario('sistema')).toBe('Sistema (automático)');
    expect(nombreUsuario(null)).toBe('Sistema (automático)');
    expect(nombreUsuario('admin@vitalis-salud.com')).toBe('admin@vitalis-salud.com');
  });
});
