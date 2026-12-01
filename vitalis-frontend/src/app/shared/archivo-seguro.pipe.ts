import { Pipe, PipeTransform } from '@angular/core';
import { SafeUrl } from '@angular/platform-browser';
import { Observable } from 'rxjs';
import { ArchivosService } from '../services/archivos.service';

/**
 * Uso: <img [src]="paciente.fotoUrl | archivoSeguro | async">
 * Baja el adjunto con el token de la sesión (ver ArchivosService).
 */
@Pipe({ name: 'archivoSeguro', standalone: true })
export class ArchivoSeguroPipe implements PipeTransform {
  constructor(private archivos: ArchivosService) {}

  transform(ruta: string | null | undefined): Observable<SafeUrl | null> {
    return this.archivos.obtener(ruta);
  }
}
