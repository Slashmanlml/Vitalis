import { Injectable } from '@angular/core';
import { HttpClient, HttpContext } from '@angular/common/http';
import { DomSanitizer, SafeUrl } from '@angular/platform-browser';
import { Observable, of } from 'rxjs';
import { catchError, map, shareReplay } from 'rxjs/operators';
import { environment } from '../../environments/environment';
import { SIN_TOAST_DE_ERROR } from '../interceptors/error.interceptor';

/**
 * Los adjuntos (estudios de la historia clínica, fotos) se piden a la API con
 * el token, como cualquier dato: ya no son archivos públicos. Un <img src> o un
 * enlace común no mandan el token, así que se descargan acá y se muestran
 * desde una URL local del navegador (blob:).
 *
 * La base guarda la ruta como "/uploads/<nombre>"; de ahí se toma solo el
 * nombre del archivo.
 */
@Injectable({ providedIn: 'root' })
export class ArchivosService {
  private cache = new Map<string, Observable<string | null>>();

  constructor(private http: HttpClient, private sanitizer: DomSanitizer) {}

  /** URL local para usar en un [src]; null si no hay archivo o no se pudo bajar. */
  obtener(ruta: string | null | undefined): Observable<SafeUrl | null> {
    return this.descargar(ruta).pipe(
      map(u => (u ? this.sanitizer.bypassSecurityTrustUrl(u) : null))
    );
  }

  /** Abre el adjunto en una pestaña nueva. */
  abrir(ruta: string | null | undefined): void {
    // La pestaña se abre ya (dentro del clic) para que el navegador no la
    // bloquee como ventana emergente; la dirección se completa al bajar.
    const ventana = window.open('', '_blank');
    this.descargar(ruta).subscribe(u => {
      if (u && ventana) ventana.location.href = u;
      else ventana?.close();
    });
  }

  private descargar(ruta: string | null | undefined): Observable<string | null> {
    const nombre = ruta?.split('/').pop();
    if (!nombre) return of(null);
    const url = `${environment.apiUrl}/uploads/${encodeURIComponent(nombre)}`;
    let pedido = this.cache.get(url);
    if (!pedido) {
      pedido = this.http.get(url, {
        responseType: 'blob',
        // Una foto que falta no merece un cartel de error en pantalla.
        context: new HttpContext().set(SIN_TOAST_DE_ERROR, true)
      }).pipe(
        map(blob => URL.createObjectURL(blob)),
        catchError(() => of(null)),
        shareReplay(1)
      );
      this.cache.set(url, pedido);
    }
    return pedido;
  }
}
