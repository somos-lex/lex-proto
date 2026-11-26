namespace Lex.Api.Features.Colas;

// Abstraccion de "ahora" para el codigo nuevo de las colas del Banco de Turnos. Solo lo usa
// ese codigo: el resto del repo sigue con DateTime.UtcNow directo, no se reemplaza nada
// existente. En los tests se sustituye por un reloj fijo para poder probar vencimientos.
public interface IReloj
{
    DateTime AhoraUtc { get; }
}

public class RelojSistema : IReloj
{
    public DateTime AhoraUtc => DateTime.UtcNow;
}
