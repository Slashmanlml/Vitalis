import { describe, it, expect } from 'vitest';
import { nombrePublico } from './nombre-publico';

describe('nombrePublico (pantalla de la sala de espera)', () => {
  it('muestra el nombre y la inicial del apellido', () => {
    expect(nombrePublico('Felipe Kowalski')).toBe('Felipe K.');
  });

  it('con nombres y apellidos compuestos usa el primer nombre y la inicial del último apellido', () => {
    expect(nombrePublico('María José Pérez Gil')).toBe('María G.');
  });

  it('tolera espacios de más y apellidos en minúscula', () => {
    expect(nombrePublico('  Ana   de la fuente ')).toBe('Ana F.');
  });

  it('nunca devuelve un texto vacío', () => {
    expect(nombrePublico('')).toBe('Paciente');
    expect(nombrePublico(null)).toBe('Paciente');
    expect(nombrePublico('Lucas')).toBe('Lucas');
  });
});
