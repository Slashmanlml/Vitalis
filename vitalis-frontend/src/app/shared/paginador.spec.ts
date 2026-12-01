import { PaginadorComponent, paginar } from './paginador';

describe('PaginadorComponent', () => {
  function crear(total: number, pagina: number, tamanio = 10) {
    const p = new PaginadorComponent();
    p.total = total; p.pagina = pagina; p.tamanio = tamanio;
    return p;
  }

  it('calcula el rango que se está mostrando', () => {
    const p = crear(95, 3);
    expect(p.paginas).toBe(10);
    expect(p.desde).toBe(21);
    expect(p.hasta).toBe(30);
    expect(crear(95, 10).hasta).toBe(95);
  });

  it('muestra todas las páginas cuando son pocas', () => {
    expect(crear(50, 1).numeros).toEqual([1, 2, 3, 4, 5]);
  });

  it('abrevia con "…" (0) cuando son muchas', () => {
    expect(crear(300, 15).numeros).toEqual([1, 0, 14, 15, 16, 0, 30]);
    expect(crear(300, 1).numeros).toEqual([1, 2, 3, 4, 0, 30]);
  });

  it('no avisa cambios a páginas fuera de rango ni a la actual', () => {
    const p = crear(30, 1);
    const emitidas: number[] = [];
    p.paginaChange.subscribe(n => emitidas.push(n));
    p.ir(0); p.ir(1); p.ir(4); p.ir(2);
    expect(emitidas).toEqual([2]);
  });

  it('paginar recorta la lista a la página pedida', () => {
    const lista = Array.from({ length: 25 }, (_, i) => i + 1);
    expect(paginar(lista, 1, 10)).toEqual([1, 2, 3, 4, 5, 6, 7, 8, 9, 10]);
    expect(paginar(lista, 3, 10)).toEqual([21, 22, 23, 24, 25]);
  });
});
