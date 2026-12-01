using Lex.Api.Data;

namespace Lex.Api.Features.Colas;

// Punto de enganche del motor de emparejamiento (ticket 05 de la serie de colas). Cada
// operacion de Colas/Entradas que cambia el estado de la cola de un canal lo llama al final,
// dentro de la misma transaccion y con el BloqueoCanal del canal ya tomado.
//
// Implementacion real: Features/Colas/Motor/ProcesadorCanal.cs. No llama SaveChangesAsync
// por su cuenta: deja todos sus cambios (vencimientos, Emparejamiento nuevos, EnPropuesta)
// pendientes en el ChangeTracker para que el UNICO SaveChanges de la operacion que lo invoco
// los persista junto con los suyos (ver comentario en esa clase sobre por que).
public interface IProcesadorCanal
{
    Task ProcesarAsync(AppDbContext db, int canalId);
}
