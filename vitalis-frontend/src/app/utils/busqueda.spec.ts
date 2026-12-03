import { describe, it, expect } from 'vitest';
import { filtrarPersonas, formatearDni, normalizar } from './busqueda';

const pacientes = [
  { id: 1, nombre: 'Sofía', apellido: 'Rodríguez', dni: '30123456' },
  { id: 2, nombre: 'Alma', apellido: 'Leiva', dni: '59984426' },
  { id: 3, nombre: 'Alma', apellido: 'Gauto', dni: '50907036' },
  { id: 4, nombre: 'Lucas', apellido: 'Almada', dni: '36123478' },
  { id: 5, nombre: 'Martín', apellido: 'Núñez', dni: '22566188' },
];

describe('normalizar', () => {
  it('saca tildes, eñes a n y mayúsculas', () => {
    expect(normalizar('  RODRÍGUEZ  Núñez ')).toBe('rodriguez nunez');
  });
  it('tolera null y undefined', () => {
    expect(normalizar(null)).toBe('');
    expect(normalizar(undefined)).toBe('');
  });
});

describe('filtrarPersonas', () => {
  it('encuentra sin tildes lo que se cargó con tildes', () => {
    expect(filtrarPersonas(pacientes, 'rodriguez').map(p => p.id)).toEqual([1]);
    expect(filtrarPersonas(pacientes, 'nunez').map(p => p.id)).toEqual([5]);
  });

  it('busca por DNI, con o sin puntos', () => {
    expect(filtrarPersonas(pacientes, '30.123').map(p => p.id)).toEqual([1]);
    expect(filtrarPersonas(pacientes, '5990').map(p => p.id)).toEqual([]);
    expect(filtrarPersonas(pacientes, '59984').map(p => p.id)).toEqual([2]);
  });

  it('exige todas las palabras, en cualquier orden', () => {
    expect(filtrarPersonas(pacientes, 'gauto alma').map(p => p.id)).toEqual([3]);
  });

  it('prioriza a quien empieza con lo escrito y después ordena por apellido', () => {
    // "alma" es el nombre de Leiva y de Gauto, y está dentro de "Almada".
    expect(filtrarPersonas(pacientes, 'alma').map(p => p.id)).toEqual([4, 3, 2]);
  });

  it('sin texto no devuelve nada y respeta el máximo', () => {
    expect(filtrarPersonas(pacientes, '   ')).toEqual([]);
    expect(filtrarPersonas(pacientes, 'a', 2)).toHaveLength(2);
  });
});

describe('formatearDni', () => {
  it('agrega los puntos de miles', () => {
    expect(formatearDni('30123456')).toBe('30.123.456');
    expect(formatearDni('6223361')).toBe('6.223.361');
  });
  it('vacío si no hay DNI', () => {
    expect(formatearDni('')).toBe('');
  });
});
