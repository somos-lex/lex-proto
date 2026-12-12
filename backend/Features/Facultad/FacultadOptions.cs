namespace Lex.Api.Features.Facultad;

// Interruptor del alta de cuentas de facultad (ODO-01). Se bindea desde la seccion
// "Facultad" de configuracion (ver appsettings.example.json). Sale apagado: mientras este
// en false, los endpoints de /api/admin/facultad/usuarios responden 404.
//
// Los permisos de AdminFacultad sobre canales y colas no dependen de esto: sin cuentas
// AdminFacultad creadas, nadie nota el cambio.
public class FacultadOptions
{
    public const string SectionName = "Facultad";

    public bool Habilitado { get; set; } = false;
}
