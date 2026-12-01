import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { AuditoriaService } from './auditoria.service';

describe('AuditoriaService', () => {
  let servicio: AuditoriaService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()]
    });
    servicio = TestBed.inject(AuditoriaService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('pide la página y los filtros al servidor, sin mandar filtros vacíos', () => {
    servicio.obtenerPagina({ pagina: 2, tamanio: 25, tabla: 'turnos', texto: '' }).subscribe();

    const req = http.expectOne(r => r.url.endsWith('/auditorias'));
    expect(req.request.params.get('pagina')).toBe('2');
    expect(req.request.params.get('tamanio')).toBe('25');
    expect(req.request.params.get('tabla')).toBe('turnos');
    expect(req.request.params.has('texto')).toBe(false);
    expect(req.request.params.has('accion')).toBe(false);
    req.flush({ items: [], total: 0, pagina: 2, tamanio: 25, tablas: [] });
  });

  it('el detalle se pide de a un registro', () => {
    servicio.obtenerUno(42).subscribe();
    http.expectOne(r => r.url.endsWith('/auditorias/42')).flush({});
  });
});
