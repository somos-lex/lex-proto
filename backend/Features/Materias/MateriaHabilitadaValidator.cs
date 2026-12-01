using Lex.Api.Common;
using Lex.Api.Data;
using Lex.Api.Domain.Entities;
using Lex.Api.Features.Servicios.Shared;
using Microsoft.EntityFrameworkCore;

namespace Lex.Api.Features.Materias;

// Extraido de PracticaService.PublicarAsync (Banco de Turnos) para que Colas/Entradas lo
// reutilice sin copiar la regla: la materia existe y esta activa, pertenece a una de las
// carreras verificadas del estudiante, y su anio cursado alcanza el anio minimo de esa
// materia. "accion" arma el mensaje de error ("publicar practicas de", "anotarte en el canal
// de"), igual que ValidarEstudianteAsync/ValidarCatalogoAsync lo dejan generico por vertical.
public interface IMateriaHabilitadaValidator
{
    Task<Materia> ValidarAsync(EstudianteHabilitado estudiante, int materiaId, string accion);
}

public class MateriaHabilitadaValidator : IMateriaHabilitadaValidator
{
    private readonly AppDbContext _db;

    public MateriaHabilitadaValidator(AppDbContext db)
    {
        _db = db;
    }

    public async Task<Materia> ValidarAsync(EstudianteHabilitado estudiante, int materiaId, string accion)
    {
        var materia = await _db.Materias.AsNoTracking()
            .FirstOrDefaultAsync(m => m.Id == materiaId && m.Activa)
            ?? throw new BadRequestException($"La materia {materiaId} no existe o está dada de baja.");

        if (!estudiante.CarrerasVerificadas.Contains(materia.CarreraId))
            throw new BadRequestException(
                $"La materia '{materia.Nombre}' no pertenece a ninguna de tus carreras verificadas.");

        if (estudiante.AnioCursado < materia.AnioMinimo)
            throw new BadRequestException(
                $"Para {accion} '{materia.Nombre}' necesitás estar en {materia.AnioMinimo}° año o superior " +
                $"(estás en {estudiante.AnioCursado}°).");

        return materia;
    }
}
