using Lex.Api.Common;
using Lex.Api.Data;
using Lex.Api.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lex.Api.Features.Facultad;

// Alta y baja de cuentas de facultad (rol AdminFacultad). Las crea un Admin de LEX: nadie
// se registra solo como facultad. La cuenta no tiene perfil de cliente ni de estudiante.
//
// No existe una entidad "catedra": el nombre de la cuenta es solo texto y todas las cuentas
// AdminFacultad tienen el mismo alcance (toda la facultad).
public class UsuarioFacultadService : IUsuarioFacultadService
{
    public const string RolAdminFacultad = "AdminFacultad";

    private readonly AppDbContext _db;
    private readonly FacultadOptions _opciones;

    public UsuarioFacultadService(AppDbContext db, IOptions<FacultadOptions> opciones)
    {
        _db = db;
        _opciones = opciones.Value;
    }

    public async Task<UsuarioFacultadCreadoResponse> CrearAsync(CrearUsuarioFacultadRequest request)
    {
        ExigirHabilitado();

        var email = request.Email.Trim();
        var nombre = request.NombreCompleto.Trim();
        if (nombre.Length == 0)
            throw new BadRequestException("Falta el nombre de la cuenta de facultad.");

        if (await _db.Usuarios.AnyAsync(u => u.Email == email))
            throw new BadRequestException($"Ya existe una cuenta con el email '{email}'. Usá otro email.");

        var rol = await _db.Roles.FirstOrDefaultAsync(r => r.Nombre == RolAdminFacultad)
            ?? throw new InvalidOperationException(
                $"El rol '{RolAdminFacultad}' no existe. ¿Se ejecutó el seeder de roles?");

        var usuario = new Usuario
        {
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.PasswordInicial),
            NombreCompleto = nombre,
            Telefono = string.IsNullOrWhiteSpace(request.Telefono) ? null : request.Telefono.Trim(),
            FechaRegistro = DateTime.UtcNow,
            Activo = true
        };
        usuario.UsuarioRoles.Add(new UsuarioRol { Rol = rol });
        _db.Usuarios.Add(usuario);

        try
        {
            await _db.SaveChangesAsync();
        }
        catch (DbUpdateException ex) when (ErroresPostgres.EsViolacionUnica(ex))
        {
            // Dos altas con el mismo email a la vez: la segunda choca con el UNIQUE.
            throw new BadRequestException($"Ya existe una cuenta con el email '{email}'. Usá otro email.");
        }

        return new UsuarioFacultadCreadoResponse(
            usuario.UsuarioId, usuario.Email, usuario.NombreCompleto, new List<string> { RolAdminFacultad });
    }

    public async Task<List<UsuarioFacultadResponse>> ListarAsync()
    {
        ExigirHabilitado();

        return await _db.Usuarios
            .AsNoTracking()
            .Where(u => u.UsuarioRoles.Any(ur => ur.Rol.Nombre == RolAdminFacultad))
            .OrderBy(u => u.NombreCompleto)
            .ThenBy(u => u.UsuarioId)
            .Select(u => new UsuarioFacultadResponse(
                u.UsuarioId, u.Email, u.NombreCompleto, u.Activo, u.FechaRegistro))
            .ToListAsync();
    }

    public async Task CambiarActivoAsync(int usuarioId, bool activo)
    {
        ExigirHabilitado();

        // Solo cuentas de facultad: cualquier otro usuario (cliente, estudiante, admin) es 404,
        // asi este endpoint no sirve para dar de baja a alguien que no es de la facultad.
        var usuario = await _db.Usuarios
            .FirstOrDefaultAsync(u => u.UsuarioId == usuarioId
                && u.UsuarioRoles.Any(ur => ur.Rol.Nombre == RolAdminFacultad))
            ?? throw new NotFoundException($"No existe una cuenta de facultad con id {usuarioId}.");

        // Limitacion conocida: dar de baja impide iniciar sesion, pero un token ya emitido
        // sigue valiendo hasta que vence (Jwt:ExpireMinutes).
        usuario.Activo = activo;
        await _db.SaveChangesAsync();
    }

    private void ExigirHabilitado()
    {
        if (!_opciones.Habilitado)
            throw new NotFoundException("Las cuentas de facultad todavía no están habilitadas.");
    }
}
