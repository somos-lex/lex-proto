using System.ComponentModel.DataAnnotations;

namespace Lex.Api.Features.Facultad;

// Los atributos de validacion van sobre el parametro del constructor, no sobre la
// propiedad: en un record posicional MVC rechaza la metadata puesta en la propiedad.
public record CrearUsuarioFacultadRequest(
    [Required(ErrorMessage = "Falta el email.")]
    [EmailAddress(ErrorMessage = "El email no tiene un formato válido.")]
    [MaxLength(150, ErrorMessage = "El email puede tener hasta 150 caracteres.")]
    string Email,

    [Required(ErrorMessage = "Falta el nombre.")]
    [MaxLength(150, ErrorMessage = "El nombre puede tener hasta 150 caracteres.")]
    string NombreCompleto,

    [MaxLength(30, ErrorMessage = "El teléfono puede tener hasta 30 caracteres.")]
    string? Telefono,

    [Required(ErrorMessage = "Falta la contraseña inicial.")]
    [MinLength(6, ErrorMessage = "La contraseña inicial tiene que tener al menos 6 caracteres.")]
    [MaxLength(100, ErrorMessage = "La contraseña inicial puede tener hasta 100 caracteres.")]
    string PasswordInicial
);

// bool? + Required: si el body no trae "activo", es un 400 y no un false silencioso.
public record CambiarActivoUsuarioFacultadRequest(
    [Required(ErrorMessage = "Falta indicar si la cuenta queda activa (activo: true o false).")]
    bool? Activo
);

// Respuesta del alta (201).
public record UsuarioFacultadCreadoResponse(
    int UsuarioId,
    string Email,
    string NombreCompleto,
    List<string> Roles
);

// Fila del listado de cuentas de facultad.
public record UsuarioFacultadResponse(
    int UsuarioId,
    string Email,
    string NombreCompleto,
    bool Activo,
    DateTime FechaRegistro
);
