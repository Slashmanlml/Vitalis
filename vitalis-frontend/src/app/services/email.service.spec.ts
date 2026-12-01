import { TestBed } from '@angular/core/testing';
import { provideHttpClient } from '@angular/common/http';
import { provideHttpClientTesting, HttpTestingController } from '@angular/common/http/testing';
import { EmailService } from './email.service';

describe('EmailService', () => {
  let servicio: EmailService;
  let http: HttpTestingController;

  beforeEach(() => {
    TestBed.configureTestingModule({
      providers: [provideHttpClient(), provideHttpClientTesting()]
    });
    servicio = TestBed.inject(EmailService);
    http = TestBed.inject(HttpTestingController);
  });

  afterEach(() => http.verify());

  it('sin filtros no manda parámetros: el backend decide el sector por el rol', () => {
    servicio.obtenerTodos().subscribe();
    const req = http.expectOne(r => r.url.endsWith('/EmailLogs'));
    expect(req.request.method).toBe('GET');
    expect(req.request.params.keys().length).toBe(0);
    req.flush([]);
  });

  it('el filtro de sector viaja como query param', () => {
    servicio.obtenerTodos(undefined, undefined, 'Enviado', 'Medicos').subscribe();
    const req = http.expectOne(r => r.url.endsWith('/EmailLogs'));
    expect(req.request.params.get('sector')).toBe('Medicos');
    expect(req.request.params.get('estado')).toBe('Enviado');
    req.flush([]);
  });

  it('el contenido de un correo se pide aparte, por id', () => {
    servicio.obtenerUno(7).subscribe();
    http.expectOne(r => r.url.endsWith('/EmailLogs/7') || r.url.endsWith('/emaillogs/7')).flush({});
  });
});
