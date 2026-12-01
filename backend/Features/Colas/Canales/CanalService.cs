using Lex.Api.Common;
using Lex.Api.Data;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace Lex.Api.Features.Colas.Canales;

// Canales de practica (tipos de practica) del Banco de Turnos: catalogo chico y curado por
// Admin, igual que Materia. Sin borrado fisico porque las entradas y emparejamientos ya
// creados lo siguen referenciando (baja logica con Activo).
public class CanalService : ICanalService
{
    private readonly AppDbContext _db;

    public CanalService(AppDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<CanalResponse>> ListarAsync(int? carreraId, bool incluirInactivos)
    {
        var query = _db.CanalesPractica.AsNoTracking();

        if (!incluirInactivos)
            query = query.Where(c => c.Activo);
        if (carreraId is int carrera)
            query = query.Where(c => c.Materia.CarreraId == carrera);

        return await Proyectar(query.OrderBy(c => c.Materia.Carrera.Nombre).ThenBy(c => c.Materia.Nombre).ThenBy(c => c.Nombre))
            .ToListAsync();
    }

    public async Task<CanalResponse> ObtenerAsync(int id, bool incluirInactivos)
    {
        var query = _db.CanalesPractica.AsNoTracking().Where(c => c.Id == id);
        if (!incluirInactivos)
            query = query.Where(c => c.Activo);

        return await Proyectar(query).FirstOrDefaultAsync()
            ?? throw new NotFoundException($"No existe el canal {id}.");
    }

    public async Task<CanalResponse> CrearAsync(CrearCanalRequest request)
    {
        var materia = await _db.Materias.FirstOrDefaultAsync(m => m.Id == request.MateriaId);
        if (materia is null || !materia.Activa)
            throw new BadRequestException(
                $"La materia {request.MateriaId} no existe o no está activa. Elegí una materia activa para crear el canal.");

        var canal = new CanalPractica
        {
            MateriaId = request.MateriaId,
            Nombre = request.Nombre.Trim(),
            TipoPaciente = request.TipoPaciente!.Value,
            DuracionMinutos = request.DuracionMinutos,
            RequisitosPrevios = request.RequisitosPrevios?.Trim(),
            Activo = true
        };
        _db.CanalesPractica.Add(canal);

        await GuardarAsync(canal.Nombre);
        return await ObtenerAsync(canal.Id, incluirInactivos: true);
    }

    public async Task<CanalResponse> ActualizarAsync(int id, ActualizarCanalRequest request)
    {
        var canal = await BuscarAsync(id);
        canal.Nombre = request.Nombre.Trim();
        canal.TipoPaciente = request.TipoPaciente!.Value;
        canal.DuracionMinutos = request.DuracionMinutos;
        canal.RequisitosPrevios = request.RequisitosPrevios?.Trim();

        await GuardarAsync(canal.Nombre);
        return await ObtenerAsync(id, incluirInactivos: true);
    }

    // Desactivar no toca las entradas ni emparejamientos ya creados: solo impide anotarse de nuevo.
    public async Task<CanalResponse> CambiarActivoAsync(int id, bool activo)
    {
        var canal = await BuscarAsync(id);
        canal.Activo = activo;
        await _db.SaveChangesAsync();
        return await ObtenerAsync(id, incluirInactivos: true);
    }

    private async Task GuardarAsync(string nombre)
    {
        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ErroresPostgres.EsViolacionUnica(ex))
        {
            throw new BadRequestException($"Ya existe un canal '{nombre}' en esa materia. Elegí otro nombre.");
        }
    }

    private async Task<CanalPractica> BuscarAsync(int id) =>
        await _db.CanalesPractica.FirstOrDefaultAsync(c => c.Id == id)
        ?? throw new NotFoundException($"No existe el canal {id}.");

    // La cantidad (nunca nombres ni ids) de entradas Esperando de cada lado: lo unico que le
    // dice a quien mira el canal si anotarse ahora lo empareja rapido.
    private static IQueryable<CanalResponse> Proyectar(IQueryable<CanalPractica> query) =>
        query.Select(c => new CanalResponse(
            c.Id,
            c.MateriaId,
            c.Materia.Nombre,
            c.Materia.CarreraId,
            c.Materia.Carrera.Nombre,
            c.Nombre,
            c.TipoPaciente,
            c.DuracionMinutos,
            c.RequisitosPrevios,
            c.Activo,
            c.Entradas.Count(e => e.Lado == LadoEntradaCola.Estudiante && e.Estado == EstadoEntradaCola.Esperando),
            c.Entradas.Count(e => e.Lado == LadoEntradaCola.Paciente && e.Estado == EstadoEntradaCola.Esperando)));
}
