import { describe, it, expect } from 'vitest';
import { alergiasQueCoinciden, nivelSeveridad } from './alergias';

const alergias = [
  { sustancia: 'Penicilina', severidad: 'Severa', activa: true },
  { sustancia: 'Ibuprofeno', severidad: 'Leve', activa: true },
  { sustancia: 'Látex', severidad: 'Moderada', activa: true },
  { sustancia: 'Aspirina', severidad: 'Leve', activa: false },
];

describe('alergiasQueCoinciden', () => {
  it('avisa ante el mismo nombre sin importar tildes ni mayúsculas', () => {
    expect(alergiasQueCoinciden(alergias, 'IBUPROFENO').map(a => a.sustancia)).toEqual(['Ibuprofeno']);
    expect(alergiasQueCoinciden(alergias, 'latex').map(a => a.sustancia)).toEqual(['Látex']);
  });
  it('avisa cuando la sustancia forma parte del medicamento', () => {
    expect(alergiasQueCoinciden(alergias, 'Benzatina penicilina G').map(a => a.sustancia)).toEqual(['Penicilina']);
  });
  it('ignora alergias inactivas y medicamentos sin relación', () => {
    expect(alergiasQueCoinciden(alergias, 'Aspirina')).toEqual([]);
    expect(alergiasQueCoinciden(alergias, 'Paracetamol')).toEqual([]);
    expect(alergiasQueCoinciden(alergias, '')).toEqual([]);
  });
});

describe('nivelSeveridad', () => {
  it('ordena severa > moderada > leve o sin dato', () => {
    expect(nivelSeveridad('Severa')).toBe(2);
    expect(nivelSeveridad('moderada')).toBe(1);
    expect(nivelSeveridad('Leve')).toBe(0);
    expect(nivelSeveridad(undefined)).toBe(0);
  });
});
