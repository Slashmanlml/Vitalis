import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { PortalService, MiReceta } from './portal.service';

describe('PortalService', () => {
  let servicio: PortalService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()]
    });
    servicio = TestBed.inject(PortalService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('misRecetas pide /portal/mis-recetas sin mandar ningún id', () => {
    const receta: MiReceta = {
      id: 1, fecha: '2026-11-05T10:00:00Z', profesionalNombre: 'Laura Martínez', especialidad: 'Pediatría',
      medicamentos: [{ nombre: 'Amoxicilina', dosis: '500 mg', frecuencia: 'cada 8 h', duracion: '7 días' }]
    };
    servicio.misRecetas().subscribe(r => expect(r).toEqual([receta]));
    const req = http.expectOne(r => r.url.endsWith('/portal/mis-recetas'));
    expect(req.request.method).toBe('GET');
    expect(req.request.params.keys().length).toBe(0);
    req.flush([receta]);
  });

  it('misIndicaciones pide /portal/mis-indicaciones sin mandar ningún id', () => {
    servicio.misIndicaciones().subscribe();
    const req = http.expectOne(r => r.url.endsWith('/portal/mis-indicaciones'));
    expect(req.request.method).toBe('GET');
    expect(req.request.params.keys().length).toBe(0);
    req.flush([]);
  });
});
