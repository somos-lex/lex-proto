using Lex.Api.Data;

namespace Lex.Api.Features.Colas;

// Punto de enganche del motor de emparejamiento (ticket 05 de la serie de colas). Cada
// operacion de Colas/Entradas que cambia el estado de la cola de un canal lo llama al final,
// dentro de la misma transaccion y con el BloqueoCanal del canal ya tomado.
public interface IProcesadorCanal
{
    Task ProcesarAsync(AppDbContext db, int canalId);
}

// Implementacion vacia: todavia no hay motor de emparejamiento. El ticket 05 la reemplaza por
// la real sin que las operaciones de Entradas tengan que cambiar.
public class ProcesadorCanalVacio : IProcesadorCanal
{
    public Task ProcesarAsync(AppDbContext db, int canalId) => Task.CompletedTask;
}
