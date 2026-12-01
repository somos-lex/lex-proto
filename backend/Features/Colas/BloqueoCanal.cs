using Lex.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Lex.Api.Features.Colas;

// Bloqueo cooperativo por canal: serializa, dentro de una misma transaccion, cualquier
// operacion de Colas (anotarse, editar franjas, renovar, cancelar, y el motor de
// emparejamiento del ticket 05) que toque el mismo canal. Se toma con
// pg_advisory_xact_lock, que solo se libera al terminar la transaccion (commit o rollback):
// nunca hay que soltarlo a mano, y una excepcion que dispara el rollback lo suelta igual.
//
// La "clase" es un numero arbitrario propio de esta familia de locks, para no pisarse con un
// pg_advisory_xact_lock de otro subsistema que use la misma clave numerica por casualidad.
public static class BloqueoCanal
{
    private const int Clase = 847_201;

    public static Task TomarAsync(AppDbContext db, int canalId) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({Clase}, {canalId})");
}
