using Lex.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace Lex.Api.Features.Diagnosticos;

// Bloqueo cooperativo por clase de diagnostico, mismo estilo que BloqueoCanal en Colas:
// serializa, dentro de una transaccion, toda operacion que mueva el cupo o la espera de una
// clase (anotarse, cancelar, confirmar, editar, resolver vencimientos), para que dos personas
// a la vez no pasen el cupo. pg_advisory_xact_lock se libera solo al terminar la transaccion.
//
// La "clase" del lock es un numero propio de esta familia, distinto del de BloqueoCanal.
public static class BloqueoClaseDiagnostico
{
    private const int Clase = 847_202;

    public static Task TomarAsync(AppDbContext db, int claseId) =>
        db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock({Clase}, {claseId})");
}
