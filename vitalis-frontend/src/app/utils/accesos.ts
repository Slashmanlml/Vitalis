/**
 * Qué pantalla del panel puede abrir cada rol: una sola tabla para el menú y
 * para el guard de las rutas.
 *
 * Hallazgo H-34 (02/12/2026): el menú escondía pantallas con condiciones
 * repetidas en el HTML (`rolUsuario === 'X' || ...`), pero las rutas solo
 * pedían haber iniciado sesión. Una recepcionista que escribía
 * /dashboard/prescripciones entraba y veía una pantalla llena de errores 403.
 * Lo que protege los datos sigue siendo el [Authorize] del backend; esto evita
 * ofrecer, por menú o por URL, lo que el backend va a negar (AGENTS.md, 7bis).
 */
import { inject } from '@angular/core';
import { CanActivateChildFn, Router } from '@angular/router';
import { rolActual } from './permisos';

export const ADMIN = 'Administrador';
export const MEDICO = 'Medico';
export const RECEPCION = 'Recepcionista';
export const FACTURACION = 'Facturacion';
const PERSONAL = [ADMIN, MEDICO, RECEPCION, FACTURACION];

export type Pantalla =
  | 'inicio' | 'pacientes' | 'turnos' | 'sala-espera' | 'atencion' | 'historia-clinica' | 'prescripciones' | 'bloqueos'
  | 'facturacion' | 'liquidaciones' | 'prestaciones' | 'reportes'
  | 'profesionales' | 'medicamentos' | 'obras-sociales' | 'especialidades'
  | 'usuarios' | 'auditorias' | 'notificaciones' | 'perfil';

export const ACCESOS: Record<Pantalla, string[]> = {
  'inicio': PERSONAL,
  'pacientes': PERSONAL,
  'turnos': [ADMIN, RECEPCION, MEDICO],
  'sala-espera': [ADMIN, RECEPCION, MEDICO],
  // La atención la registra el médico del turno (el backend lo exige).
  'atencion': [MEDICO],
  'historia-clinica': [MEDICO],
  'prescripciones': [MEDICO],
  'bloqueos': [ADMIN, RECEPCION, MEDICO],
  'facturacion': [ADMIN, FACTURACION],
  'liquidaciones': [ADMIN, FACTURACION],
  'prestaciones': [ADMIN, FACTURACION],
  // Facturación ve solo la pestaña financiera (H-65, decidido por José el 06/12).
  'reportes': [ADMIN, FACTURACION],
  'profesionales': [ADMIN, RECEPCION, FACTURACION],
  'medicamentos': [ADMIN, MEDICO],
  // Catálogos administrativos: no son del ámbito del médico (03/12).
  'obras-sociales': [ADMIN, RECEPCION, FACTURACION],
  'especialidades': [ADMIN, RECEPCION],
  'usuarios': [ADMIN],
  'auditorias': [ADMIN],
  'notificaciones': [ADMIN, RECEPCION],
  'perfil': PERSONAL
};

/** True si `rol` puede abrir la pantalla. */
export function rolPuedeVer(rol: string, pantalla: Pantalla): boolean {
  return ACCESOS[pantalla].includes(rol);
}

/** True si el rol de la sesión actual puede abrir la pantalla. */
export function puedeVer(pantalla: Pantalla): boolean {
  return rolPuedeVer(rolActual(), pantalla);
}

/** Pantalla a la que pertenece una ruta hija del panel ('pacientes/:id' → 'pacientes'). */
export function pantallaDeRuta(path: string | undefined): Pantalla | null {
  const raiz = (path ?? '').split('/')[0];
  if (raiz === '') return 'inicio';
  return raiz in ACCESOS ? (raiz as Pantalla) : null;
}

/**
 * Guard de las rutas hijas de /dashboard: si el rol no puede ver la pantalla,
 * vuelve al inicio del panel en vez de mostrar una pantalla que falla.
 */
export const accesoPantallaGuard: CanActivateChildFn = (ruta) => {
  const pantalla = pantallaDeRuta(ruta.routeConfig?.path);
  if (pantalla === null || puedeVer(pantalla)) return true;
  return inject(Router).createUrlTree(['/dashboard']);
};
