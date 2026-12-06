import { Injectable } from '@angular/core';

@Injectable({ providedIn: 'root' })
export class PrintService {
  /**
   * @param documento true cuando el contenido ya es un documento completo (con
   * su encabezado, sus datos y su pie, como la historia clínica o la receta):
   * no se le agrega el encabezado y el pie genéricos de Vitalis.
   */
  imprimir(elementId: string, titulo: string, documento = false) {
    const el = document.getElementById(elementId);
    if (!el) {
      // Antes salía en silencio: el usuario tocaba "Imprimir" y no pasaba nada.
      console.error(`No se encontró el contenido a imprimir (#${elementId}).`);
      return;
    }

    // El titulo suele incluir el nombre del paciente. Se escapa antes de
    // insertarlo en el documento: document.write interpreta HTML, y un nombre
    // como "<img src=x onerror=...>" se ejecutaria en una ventana del mismo
    // origen. La CSP de nginx ayuda, pero no reemplaza el escape.
    const tituloSeguro = this.escaparHtml(titulo);

    // Las hojas enlazadas se copian con su dirección ABSOLUTA. Con la ruta
    // relativa del index (styles-XXXX.css), la ventana nueva la resolvía contra
    // la URL de la pantalla (/dashboard/styles-XXXX.css), el servidor devolvía
    // el index.html y se perdían los tokens de papel: la hoja salía sin colores
    // ni bordes (H-40).
    const estilos = Array.from(document.querySelectorAll('style, link[rel="stylesheet"]'))
      .map(s => s instanceof HTMLLinkElement
        ? `<link rel="stylesheet" href="${this.escaparHtml(s.href)}">`
        : s.outerHTML)
      .join('\n');

    const html = `
      <!DOCTYPE html>
      <html>
      <head>
        <title>${tituloSeguro}</title>
        ${estilos}
        <style>
          /* Esta ventana hereda las hojas de estilo de la aplicacion, incluida la
             regla @media (prefers-color-scheme: dark) de styles.css. Por eso todo
             lo de aca usa los tokens de PAPEL, que no tienen variante oscura: sin
             ellos, imprimir con el tema oscuro del sistema puesto produce una hoja
             negra con letras blancas. */
          html { background: var(--paper-bg); }
          body {
            padding: 40px;
            font-family: 'Segoe UI', system-ui, sans-serif;
            background: var(--paper-bg);
            color: var(--paper-text);
          }
          .no-print { display: none !important; }
          .print-header { text-align: center; margin-bottom: 30px; border-bottom: 2px solid var(--paper-accent); padding-bottom: 15px; }
          .print-header h1 { margin: 0; font-size: 20px; color: var(--paper-text); }
          .print-header p { margin: 4px 0 0; color: var(--paper-text-muted); font-size: 13px; }
          table { width: 100%; border-collapse: collapse; margin: 16px 0; }
          th { background: var(--paper-bg-soft); padding: 10px 12px; text-align: left; font-size: 12px; font-weight: 600; color: var(--paper-text-muted); border-bottom: 2px solid var(--paper-border-light); }
          td { padding: 10px 12px; font-size: 13px; border-bottom: 1px solid var(--paper-border-light); }
          .print-footer { margin-top: 40px; text-align: center; color: var(--paper-text-muted); font-size: 11px; border-top: 1px solid var(--paper-border-light); padding-top: 15px; }
          @media print {
            body { padding: 0; }
            /* Documento foliado: número de página en cada hoja (Ley 26.529, art. 12). */
            @page {
              margin: 18mm 16mm 20mm;
              @bottom-right { content: "Página " counter(page) " de " counter(pages); font-size: 9px; color: var(--paper-text-muted); }
            }
            /* Sin esto los navegadores omiten fondos al imprimir y las celdas
               sombreadas de la tabla salen en blanco. */
            * { -webkit-print-color-adjust: exact; print-color-adjust: exact; }
          }
        </style>
      </head>
      <body>
        ${documento ? '' : `<div class="print-header">
          <h1>${tituloSeguro}</h1>
          <p>Vitalis - Sistema de Gestión Médica</p>
        </div>`}
        ${el.innerHTML}
        ${documento ? '' : `<div class="print-footer">
          <p>Emitido el ${new Date().toLocaleDateString('es-AR', { day: 'numeric', month: 'long', year: 'numeric', hour: '2-digit', minute: '2-digit' })}</p>
        </div>`}
      </body>
      </html>
    `;

    // Se imprime desde un iframe oculto y no desde una ventana nueva: antes se
    // abría una pestaña "about:blank" con la hoja, que quedaba abierta y
    // confundía (03/12, pedido de José). El iframe es del mismo origen, hereda
    // la CSP y desaparece al terminar.
    const marco = document.createElement('iframe');
    marco.setAttribute('aria-hidden', 'true');
    marco.setAttribute('tabindex', '-1');
    marco.style.cssText = 'position:fixed;right:0;bottom:0;width:0;height:0;border:0;';
    document.body.appendChild(marco);
    const win = marco.contentWindow;
    const doc = marco.contentDocument;
    if (!win || !doc) {
      console.error('No se pudo preparar la hoja de impresión.');
      marco.remove();
      return;
    }
    doc.open();
    doc.write(html);
    doc.close();

    // La orden de imprimir sale de esta ventana y no de un <script> escrito
    // dentro de la nueva. Antes iba un script embebido: la ventana en blanco
    // hereda la Content-Security-Policy de la app (script-src 'self'), que
    // bloquea los scripts en línea, así que con nginx el diálogo de impresión
    // nunca aparecía. En desarrollo (ng serve, sin CSP) sí andaba, por eso no
    // se notó. Se espera a que carguen las hojas de estilo copiadas.
    // El nombre que propone "Guardar como PDF" sale del título de la página:
    // mientras dura la impresión se usa el del documento.
    const tituloOriginal = document.title;
    let impreso = false;
    let limpiado = false;
    const limpiar = () => {
      if (limpiado) return;
      limpiado = true;
      document.title = tituloOriginal;
      setTimeout(() => marco.remove(), 300);
    };
    const disparar = () => {
      if (impreso) return;
      impreso = true;
      document.title = titulo;
      win.focus();
      win.print();
      // print() bloquea hasta que se cierra el diálogo en la mayoría de los
      // navegadores; afterprint cubre a los que no.
      setTimeout(limpiar, 1000);
    };
    win.addEventListener('afterprint', limpiar);
    marco.addEventListener('load', () => setTimeout(disparar, 100));
    setTimeout(disparar, 800);
  }

  private escaparHtml(texto: string): string {
    return texto
      .replace(/&/g, '&amp;')
      .replace(/</g, '&lt;')
      .replace(/>/g, '&gt;')
      .replace(/"/g, '&quot;')
      .replace(/'/g, '&#39;');
  }
}
