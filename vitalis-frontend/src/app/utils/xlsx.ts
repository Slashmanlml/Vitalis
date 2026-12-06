/**
 * Planilla de Excel (.xlsx) armada en el navegador, sin dependencias (06/12).
 *
 * Antes se exportaba un CSV: se abría en Excel pero plano, sin formato. Se
 * probó la librería exceljs y trae dependencias con vulnerabilidades
 * conocidas (npm audit), así que se escribe el formato directamente: un .xlsx
 * es un ZIP con unos pocos XML (Office Open XML, ECMA-376). El ZIP va sin
 * compresión ("stored"), que es válido y suficiente para unos cientos de filas.
 *
 * Lo que da: título y período arriba, encabezado con color, anchos de columna,
 * importes en pesos, fechas reales (ordenables y filtrables), encabezado fijo,
 * filtros y una fila de totales con SUBTOTAL (respeta los filtros).
 */

export type TipoColumna = 'texto' | 'numero' | 'moneda' | 'fecha' | 'fechaHora';

export interface ColumnaXlsx {
  titulo: string;
  ancho: number;
  tipo?: TipoColumna;
  /** Si es true, la fila de totales suma esta columna. */
  total?: boolean;
}

export type ValorXlsx = string | number | Date | null | undefined;

export interface HojaXlsx {
  nombreHoja: string;
  titulo: string;
  subtitulo?: string;
  columnas: ColumnaXlsx[];
  filas: ValorXlsx[][];
}

// Índices de estilo (cellXfs en styles.xml).
const E = { titulo: 1, subtitulo: 2, encabezado: 3, texto: 4, moneda: 5, fecha: 6, fechaHora: 7, numero: 8, totalTexto: 9, totalMoneda: 10, totalNumero: 11 };

const FILA_ENCABEZADO = 4;

export function crearXlsx(hoja: HojaXlsx): Blob {
  const archivos: [string, string][] = [
    ['[Content_Types].xml', tiposDeContenido()],
    ['_rels/.rels', relacionesRaiz()],
    ['docProps/app.xml', '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Properties xmlns="http://schemas.openxmlformats.org/officeDocument/2006/extended-properties"><Application>Vitalis</Application></Properties>'],
    ['xl/workbook.xml', libro(hoja)],
    ['xl/_rels/workbook.xml.rels', relacionesLibro()],
    ['xl/styles.xml', estilos()],
    ['xl/worksheets/sheet1.xml', hojaXml(hoja)],
  ];
  const zip = crearZip(archivos.map(([nombre, xml]) => [nombre, new TextEncoder().encode(xml)]));
  return new Blob([zip.buffer as ArrayBuffer], { type: 'application/vnd.openxmlformats-officedocument.spreadsheetml.sheet' });
}

export function descargarXlsx(hoja: HojaXlsx, nombreArchivo: string): void {
  const url = URL.createObjectURL(crearXlsx(hoja));
  const a = document.createElement('a');
  a.href = url;
  a.download = nombreArchivo.endsWith('.xlsx') ? nombreArchivo : `${nombreArchivo}.xlsx`;
  document.body.appendChild(a);
  a.click();
  a.remove();
  setTimeout(() => URL.revokeObjectURL(url), 1000);
}

// ---------------------------------------------------------------- hoja

function hojaXml(h: HojaXlsx): string {
  const n = h.columnas.length;
  const ultimaCol = letraColumna(n - 1);
  const primeraDato = FILA_ENCABEZADO + 1;
  const ultimaDato = FILA_ENCABEZADO + h.filas.length;
  const filas: string[] = [];

  filas.push(`<row r="1" ht="24" customHeight="1">${celdaTexto('A1', h.titulo, E.titulo)}</row>`);
  if (h.subtitulo) filas.push(`<row r="2">${celdaTexto('A2', h.subtitulo, E.subtitulo)}</row>`);
  filas.push(`<row r="${FILA_ENCABEZADO}" ht="20" customHeight="1">${h.columnas.map((c, i) => celdaTexto(`${letraColumna(i)}${FILA_ENCABEZADO}`, c.titulo, E.encabezado)).join('')}</row>`);

  h.filas.forEach((fila, k) => {
    const r = primeraDato + k;
    const celdas = h.columnas.map((c, i) => celda(`${letraColumna(i)}${r}`, fila[i], c.tipo ?? 'texto')).join('');
    filas.push(`<row r="${r}">${celdas}</row>`);
  });

  const hayTotales = h.columnas.some(c => c.total) && h.filas.length > 0;
  if (hayTotales) {
    const r = ultimaDato + 1;
    const celdas = h.columnas.map((c, i) => {
      const ref = `${letraColumna(i)}${r}`;
      if (i === 0) return celdaTexto(ref, 'Total', E.totalTexto);
      if (!c.total) return `<c r="${ref}" s="${E.totalTexto}"/>`;
      const col = letraColumna(i);
      const estilo = c.tipo === 'moneda' ? E.totalMoneda : E.totalNumero;
      return `<c r="${ref}" s="${estilo}"><f>SUBTOTAL(9,${col}${primeraDato}:${col}${ultimaDato})</f></c>`;
    }).join('');
    filas.push(`<row r="${r}">${celdas}</row>`);
  }

  const cols = h.columnas.map((c, i) => `<col min="${i + 1}" max="${i + 1}" width="${c.ancho}" customWidth="1"/>`).join('');
  const rangoFiltro = `A${FILA_ENCABEZADO}:${ultimaCol}${Math.max(ultimaDato, FILA_ENCABEZADO)}`;
  const combinadas = [`<mergeCell ref="A1:${ultimaCol}1"/>`, h.subtitulo ? `<mergeCell ref="A2:${ultimaCol}2"/>` : ''].join('');

  return `<?xml version="1.0" encoding="UTF-8" standalone="yes"?>`
    + `<worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">`
    + `<sheetPr><pageSetUpPr fitToPage="1"/></sheetPr>`
    + `<sheetViews><sheetView workbookViewId="0" showGridLines="0"><pane ySplit="${FILA_ENCABEZADO}" topLeftCell="A${primeraDato}" activePane="bottomLeft" state="frozen"/></sheetView></sheetViews>`
    + `<sheetFormatPr defaultRowHeight="16"/>`
    + `<cols>${cols}</cols>`
    + `<sheetData>${filas.join('')}</sheetData>`
    + `<autoFilter ref="${rangoFiltro}"/>`
    + `<mergeCells count="${h.subtitulo ? 2 : 1}">${combinadas}</mergeCells>`
    + `<pageMargins left="0.5" right="0.5" top="0.6" bottom="0.6" header="0.3" footer="0.3"/>`
    + `<pageSetup orientation="landscape" fitToWidth="1" fitToHeight="0"/>`
    + `</worksheet>`;
}

function celda(ref: string, valor: ValorXlsx, tipo: TipoColumna): string {
  if (valor === null || valor === undefined || valor === '') return `<c r="${ref}" s="${E.texto}"/>`;
  if (tipo === 'fecha' || tipo === 'fechaHora') {
    const d = valor instanceof Date ? valor : new Date(valor);
    if (isNaN(d.getTime())) return celdaTexto(ref, String(valor), E.texto);
    return `<c r="${ref}" s="${tipo === 'fecha' ? E.fecha : E.fechaHora}"><v>${serialExcel(d)}</v></c>`;
  }
  if (tipo === 'moneda' || tipo === 'numero') {
    const num = typeof valor === 'number' ? valor : Number(valor);
    if (!isFinite(num)) return celdaTexto(ref, String(valor), E.texto);
    return `<c r="${ref}" s="${tipo === 'moneda' ? E.moneda : E.numero}"><v>${num}</v></c>`;
  }
  return celdaTexto(ref, String(valor), E.texto);
}

function celdaTexto(ref: string, texto: string, estilo: number): string {
  return `<c r="${ref}" t="inlineStr" s="${estilo}"><is><t xml:space="preserve">${escapar(texto)}</t></is></c>`;
}

/** Excel cuenta días desde el 30/12/1899, en hora local (sin zona). */
export function serialExcel(d: Date): number {
  const base = Date.UTC(1899, 11, 30);
  const local = Date.UTC(d.getFullYear(), d.getMonth(), d.getDate(), d.getHours(), d.getMinutes(), d.getSeconds());
  // Al segundo: así una hora 10:00 no aparece como 10:00:00,288.
  return Math.round((local - base) / 1000) / 86400;
}

export function letraColumna(i: number): string {
  let s = '';
  for (let n = i + 1; n > 0; n = Math.floor((n - 1) / 26)) s = String.fromCharCode(65 + ((n - 1) % 26)) + s;
  return s;
}

function escapar(t: string): string {
  return t.replace(/&/g, '&amp;').replace(/</g, '&lt;').replace(/>/g, '&gt;').replace(/"/g, '&quot;')
    // Caracteres de control que XML no admite.
    .replace(/[\u0000-\u0008\u000B\u000C\u000E-\u001F]/g, '');
}

// ---------------------------------------------------------------- partes fijas

function tiposDeContenido(): string {
  return `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">`
    + `<Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/>`
    + `<Default Extension="xml" ContentType="application/xml"/>`
    + `<Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/>`
    + `<Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/>`
    + `<Override PartName="/xl/styles.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml"/>`
    + `<Override PartName="/docProps/app.xml" ContentType="application/vnd.openxmlformats-officedocument.extended-properties+xml"/>`
    + `</Types>`;
}

function relacionesRaiz(): string {
  return `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">`
    + `<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/>`
    + `<Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/extended-properties" Target="docProps/app.xml"/>`
    + `</Relationships>`;
}

function relacionesLibro(): string {
  return `<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships">`
    + `<Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/>`
    + `<Relationship Id="rId2" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles" Target="styles.xml"/>`
    + `</Relationships>`;
}

function libro(h: HojaXlsx): string {
  const nombre = h.nombreHoja.replace(/[\\/?*[\]:]/g, ' ').slice(0, 31) || 'Hoja1';
  const ultimaCol = letraColumna(h.columnas.length - 1);
  const ultimaFila = Math.max(FILA_ENCABEZADO + h.filas.length, FILA_ENCABEZADO);
  return `<?xml version="1.0" encoding="UTF-8" standalone="yes"?>`
    + `<workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships">`
    + `<sheets><sheet name="${escapar(nombre)}" sheetId="1" r:id="rId1"/></sheets>`
    + `<definedNames><definedName name="_xlnm._FilterDatabase" localSheetId="0" hidden="1">'${escapar(nombre).replace(/'/g, "''")}'!$A$${FILA_ENCABEZADO}:$${ultimaCol}$${ultimaFila}</definedName></definedNames>`
    + `<calcPr calcId="191029" fullCalcOnLoad="1"/>`
    + `</workbook>`;
}

/**
 * Colores de la marca (los mismos tonos que la interfaz: tinta y laguna).
 * Un .xlsx necesita colores ARGB literales: no hay tokens CSS en Excel.
 */
function estilos(): string {
  const tinta = 'FF12343B', laguna = 'FF0F6E6A', suave = 'FFE7EDEB', borde = 'FFD9E1DF', gris = 'FF56696D';
  const b = `<border><left style="thin"><color rgb="${borde}"/></left><right style="thin"><color rgb="${borde}"/></right><top style="thin"><color rgb="${borde}"/></top><bottom style="thin"><color rgb="${borde}"/></bottom><diagonal/></border>`;
  return `<?xml version="1.0" encoding="UTF-8" standalone="yes"?>`
    + `<styleSheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main">`
    + `<numFmts count="3"><numFmt numFmtId="164" formatCode="&quot;$&quot;\\ #,##0.00"/><numFmt numFmtId="165" formatCode="dd/mm/yyyy"/><numFmt numFmtId="166" formatCode="dd/mm/yyyy\\ hh:mm"/></numFmts>`
    + `<fonts count="5">`
    + `<font><sz val="11"/><color rgb="${tinta}"/><name val="Calibri"/><family val="2"/></font>`
    + `<font><b/><sz val="15"/><color rgb="${laguna}"/><name val="Calibri"/><family val="2"/></font>`
    + `<font><sz val="10"/><color rgb="${gris}"/><name val="Calibri"/><family val="2"/></font>`
    + `<font><b/><sz val="11"/><color rgb="FFFFFFFF"/><name val="Calibri"/><family val="2"/></font>`
    + `<font><b/><sz val="11"/><color rgb="${tinta}"/><name val="Calibri"/><family val="2"/></font>`
    + `</fonts>`
    + `<fills count="4"><fill><patternFill patternType="none"/></fill><fill><patternFill patternType="gray125"/></fill>`
    + `<fill><patternFill patternType="solid"><fgColor rgb="${laguna}"/><bgColor indexed="64"/></patternFill></fill>`
    + `<fill><patternFill patternType="solid"><fgColor rgb="${suave}"/><bgColor indexed="64"/></patternFill></fill></fills>`
    + `<borders count="2"><border><left/><right/><top/><bottom/><diagonal/></border>${b}</borders>`
    + `<cellStyleXfs count="1"><xf numFmtId="0" fontId="0" fillId="0" borderId="0"/></cellStyleXfs>`
    + `<cellXfs count="12">`
    + `<xf numFmtId="0" fontId="0" fillId="0" borderId="0" xfId="0"/>`
    + `<xf numFmtId="0" fontId="1" fillId="0" borderId="0" xfId="0" applyFont="1"/>`
    + `<xf numFmtId="0" fontId="2" fillId="0" borderId="0" xfId="0" applyFont="1"/>`
    + `<xf numFmtId="0" fontId="3" fillId="2" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1" applyAlignment="1"><alignment vertical="center"/></xf>`
    + `<xf numFmtId="0" fontId="0" fillId="0" borderId="1" xfId="0" applyBorder="1" applyAlignment="1"><alignment vertical="center"/></xf>`
    + `<xf numFmtId="164" fontId="0" fillId="0" borderId="1" xfId="0" applyNumberFormat="1" applyBorder="1"/>`
    + `<xf numFmtId="165" fontId="0" fillId="0" borderId="1" xfId="0" applyNumberFormat="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left"/></xf>`
    + `<xf numFmtId="166" fontId="0" fillId="0" borderId="1" xfId="0" applyNumberFormat="1" applyBorder="1" applyAlignment="1"><alignment horizontal="left"/></xf>`
    + `<xf numFmtId="3" fontId="0" fillId="0" borderId="1" xfId="0" applyNumberFormat="1" applyBorder="1"/>`
    + `<xf numFmtId="0" fontId="4" fillId="3" borderId="1" xfId="0" applyFont="1" applyFill="1" applyBorder="1"/>`
    + `<xf numFmtId="164" fontId="4" fillId="3" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1"/>`
    + `<xf numFmtId="3" fontId="4" fillId="3" borderId="1" xfId="0" applyNumberFormat="1" applyFont="1" applyFill="1" applyBorder="1"/>`
    + `</cellXfs>`
    + `<cellStyles count="1"><cellStyle name="Normal" xfId="0" builtinId="0"/></cellStyles>`
    + `</styleSheet>`;
}

// ---------------------------------------------------------------- ZIP sin compresión

const TABLA_CRC = (() => {
  const t = new Uint32Array(256);
  for (let n = 0; n < 256; n++) {
    let c = n;
    for (let k = 0; k < 8; k++) c = c & 1 ? 0xEDB88320 ^ (c >>> 1) : c >>> 1;
    t[n] = c >>> 0;
  }
  return t;
})();

export function crc32(datos: Uint8Array): number {
  let c = 0xFFFFFFFF;
  for (let i = 0; i < datos.length; i++) c = TABLA_CRC[(c ^ datos[i]) & 0xFF] ^ (c >>> 8);
  return (c ^ 0xFFFFFFFF) >>> 0;
}

export function crearZip(archivos: [string, Uint8Array][]): Uint8Array {
  const enc = new TextEncoder();
  const ahora = new Date();
  const hora = (ahora.getHours() << 11) | (ahora.getMinutes() << 5) | Math.floor(ahora.getSeconds() / 2);
  const fecha = ((ahora.getFullYear() - 1980) << 9) | ((ahora.getMonth() + 1) << 5) | ahora.getDate();
  const locales: Uint8Array[] = [];
  const centrales: Uint8Array[] = [];
  let desplazamiento = 0;

  for (const [nombre, datos] of archivos) {
    const n = enc.encode(nombre);
    const crc = crc32(datos);
    const local = new DataView(new ArrayBuffer(30));
    local.setUint32(0, 0x04034b50, true);
    local.setUint16(4, 20, true);
    local.setUint16(6, 0x0800, true); // nombres en UTF-8
    local.setUint16(8, 0, true);      // sin compresión
    local.setUint16(10, hora, true);
    local.setUint16(12, fecha, true);
    local.setUint32(14, crc, true);
    local.setUint32(18, datos.length, true);
    local.setUint32(22, datos.length, true);
    local.setUint16(26, n.length, true);
    local.setUint16(28, 0, true);
    locales.push(new Uint8Array(local.buffer), n, datos);

    const central = new DataView(new ArrayBuffer(46));
    central.setUint32(0, 0x02014b50, true);
    central.setUint16(4, 20, true);
    central.setUint16(6, 20, true);
    central.setUint16(8, 0x0800, true);
    central.setUint16(10, 0, true);
    central.setUint16(12, hora, true);
    central.setUint16(14, fecha, true);
    central.setUint32(16, crc, true);
    central.setUint32(20, datos.length, true);
    central.setUint32(24, datos.length, true);
    central.setUint16(28, n.length, true);
    central.setUint32(42, desplazamiento, true);
    centrales.push(new Uint8Array(central.buffer), n);

    desplazamiento += 30 + n.length + datos.length;
  }

  const tamCentral = centrales.reduce((s, p) => s + p.length, 0);
  const fin = new DataView(new ArrayBuffer(22));
  fin.setUint32(0, 0x06054b50, true);
  fin.setUint16(8, archivos.length, true);
  fin.setUint16(10, archivos.length, true);
  fin.setUint32(12, tamCentral, true);
  fin.setUint32(16, desplazamiento, true);

  const partes = [...locales, ...centrales, new Uint8Array(fin.buffer)];
  const total = partes.reduce((s, p) => s + p.length, 0);
  const salida = new Uint8Array(total);
  let pos = 0;
  for (const p of partes) { salida.set(p, pos); pos += p.length; }
  return salida;
}
