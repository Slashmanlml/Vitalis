/**
 * Nombre para mostrar de un medio de pago. En la base se guarda la forma corta
 * ("Tarjeta Crédito"), la misma que usa el formulario de cobro como valor; en
 * pantalla se muestra igual que en ese formulario ("Tarjeta de crédito").
 */
const NOMBRES: Record<string, string> = {
  'Tarjeta Crédito': 'Tarjeta de crédito',
  'Tarjeta de Crédito': 'Tarjeta de crédito',
  'Tarjeta Débito': 'Tarjeta de débito',
  'Tarjeta de Débito': 'Tarjeta de débito'
};

export function nombreMedioPago(medio: string | null | undefined): string {
  if (!medio) return '';
  return NOMBRES[medio.trim()] ?? medio;
}
