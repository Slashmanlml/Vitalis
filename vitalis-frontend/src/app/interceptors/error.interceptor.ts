import { Injectable } from '@angular/core';
import {
  HttpRequest,
  HttpHandler,
  HttpEvent,
  HttpInterceptor,
  HttpErrorResponse,
  HttpContextToken
} from '@angular/common/http';
import { Observable, throwError } from 'rxjs';
import { catchError } from 'rxjs/operators';
import { ToastService } from '../services/toast.service';

/**
 * Las pantallas públicas (login, registro, confirmar correo) muestran el error
 * dentro del formulario. Con este token el interceptor no agrega además un
 * toast, ni redirige al login ante un 401 (que ahí significa "contraseña
 * incorrecta", no "sesión vencida").
 */
export const SIN_TOAST_DE_ERROR = new HttpContextToken<boolean>(() => false);

@Injectable()
export class ErrorInterceptor implements HttpInterceptor {
  constructor(private toastService: ToastService) {}

  intercept(request: HttpRequest<unknown>, next: HttpHandler): Observable<HttpEvent<unknown>> {
    return next.handle(request).pipe(
      catchError((error: HttpErrorResponse) => {
        if (request.context.get(SIN_TOAST_DE_ERROR)) {
          return throwError(() => error);
        }

        let mensaje = 'Error de conexión con el servidor';

        if (error.error instanceof ErrorEvent) {
          mensaje = 'Error de red. Revisá tu conexión.';
        } else {
          if (typeof error.error === 'object' && error.error?.mensaje) {
            mensaje = error.error.mensaje;
          } else if (typeof error.error === 'object' && error.error?.errors) {
            // ValidationProblemDetails de ASP.NET Core: { errors: { Campo: ["mensaje", ...] } }
            const primerCampo = Object.values(error.error.errors as Record<string, string[]>)[0];
            mensaje = primerCampo?.[0] ?? error.error.title ?? mensaje;
          } else if (error.status === 0) {
            mensaje = 'No se puede conectar al servidor';
          } else if (error.status === 401) {
            mensaje = 'Tu sesión venció. Iniciá sesión de nuevo.';
            localStorage.removeItem('token');
            window.location.href = '/login';
          } else if (error.status === 403) {
            mensaje = 'No tenés permiso para hacer esto';
          } else if (error.status === 404) {
            mensaje = 'No se encontró lo que buscabas';
          } else if (error.status === 500) {
            mensaje = 'Hubo un error en el servidor. Probá de nuevo en un momento.';
          }
        }

        this.toastService.error(mensaje);
        console.error(`[HTTP Error ${error.status}]:`, mensaje, error);
        return throwError(() => error);
      })
    );
  }
}
