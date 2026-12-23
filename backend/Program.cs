using System.Text;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Lex.Api.Common;
using Lex.Api.Data;
using Lex.Api.Features.Admin;
using Lex.Api.Features.Auth;
using Lex.Api.Features.Colas;
using Lex.Api.Features.Colas.Admin;
using Lex.Api.Features.Colas.Canales;
using Lex.Api.Features.Colas.Emparejamientos;
using Lex.Api.Features.Colas.Entradas;
using Lex.Api.Features.Diagnosticos;
using Lex.Api.Features.Colas.Motor;
using Lex.Api.Features.Colas.Sanciones;
using Lex.Api.Features.Demo;
using Lex.Api.Features.Disponibilidad;
using Lex.Api.Features.Materias;
using Lex.Api.Features.Practicas;
using Lex.Api.Features.Pacientes;
using Lex.Api.Features.Pagos;
using Lex.Api.Features.Perfil;
using Lex.Api.Features.Postulaciones;
using Lex.Api.Features.Resenas;
using Lex.Api.Features.Sesiones;
using Lex.Api.Features.Servicios.Clase;
using Lex.Api.Features.Servicios.ProyectoCerrado;
using Lex.Api.Features.Servicios.Salud;
using Lex.Api.Features.Servicios.Shared;
using Lex.Api.Features.Solicitudes;
using Lex.Api.Features.Trabajos.Clase;
using Lex.Api.Features.Trabajos.ProyectoCerrado;
using Lex.Api.Features.Trabajos.Salud;
using Lex.Api.Features.Trabajos.Shared;
using Lex.Api.Features.Turnos;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;

var builder = WebApplication.CreateBuilder(args);

// --- EF Core: PostgreSQL (Npgsql) ---
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection")));

// --- Servicios de aplicacion ---
builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IPerfilService, PerfilService>();
builder.Services.AddScoped<IServicioService, ServicioService>();
builder.Services.AddScoped<IServicioPublicacionValidator, ServicioPublicacionValidator>();
builder.Services.AddScoped<IServicioProyectoCerradoService, ServicioProyectoCerradoService>();
builder.Services.AddScoped<IServicioClaseService, ServicioClaseService>();
builder.Services.AddScoped<IServicioSaludService, ServicioSaludService>();
builder.Services.AddScoped<ITrabajoService, TrabajoService>();
builder.Services.AddScoped<ITrabajoProyectoCerradoService, TrabajoProyectoCerradoService>();
builder.Services.AddScoped<ITrabajoClaseService, TrabajoClaseService>();
builder.Services.AddScoped<ITrabajoSaludService, TrabajoSaludService>();
builder.Services.AddScoped<ISolicitudService, SolicitudService>();
builder.Services.AddScoped<IPostulacionService, PostulacionService>();
builder.Services.AddScoped<IPacienteService, PacienteService>();
builder.Services.AddScoped<IPagoService, PagoService>();
builder.Services.AddScoped<IResenaService, ResenaService>();
builder.Services.AddScoped<IDisponibilidadService, DisponibilidadService>();
builder.Services.AddScoped<ITurnoService, TurnoService>();
builder.Services.AddScoped<IValidadorTurnosService, ValidadorTurnosService>();
builder.Services.AddScoped<ISesionService, SesionService>();
builder.Services.AddScoped<IDemoService, DemoService>();
builder.Services.AddScoped<IVerificacionService, VerificacionService>();
builder.Services.AddScoped<IMateriaService, MateriaService>();
builder.Services.AddScoped<IMateriaHabilitadaValidator, MateriaHabilitadaValidator>();
builder.Services.AddScoped<IPracticaService, PracticaService>();
builder.Services.AddScoped<IInscripcionService, InscripcionService>();
builder.Services.AddScoped<ICanalService, CanalService>();
builder.Services.AddScoped<IDiagnosticoService, DiagnosticoService>();
builder.Services.AddScoped<IInscripcionDiagnosticoService, InscripcionDiagnosticoService>();
builder.Services.AddScoped<IDerivacionService, DerivacionService>();

// --- Parametros de negocio (take rate, etc.) ---
builder.Services.Configure<Lex.Api.Common.LexOptions>(
    builder.Configuration.GetSection(Lex.Api.Common.LexOptions.SectionName));

// --- Colas del Banco de Turnos: parametros + reloj (solo los usa ese codigo nuevo) ---
builder.Services.Configure<ColasOptions>(
    builder.Configuration.GetSection(ColasOptions.SectionName));
builder.Services.AddSingleton<IReloj, RelojSistema>();
builder.Services.Configure<DiagnosticoOptions>(
    builder.Configuration.GetSection(DiagnosticoOptions.SectionName));
builder.Services.AddScoped<IPlantonService, PlantonService>();
builder.Services.AddScoped<IProcesadorCanal, ProcesadorCanal>();
builder.Services.AddScoped<IEntradaService, EntradaService>();
builder.Services.AddScoped<IEmparejamientoService, EmparejamientoService>();
builder.Services.AddScoped<IColasAdminService, ColasAdminService>();

// --- Cuentas de facultad (ODO-01): alta/baja por un Admin de LEX ---
builder.Services.AddScoped<Lex.Api.Features.Facultad.IUsuarioFacultadService, Lex.Api.Features.Facultad.UsuarioFacultadService>();

// --- CORS: origins permitidos desde configuracion (coma-separado) ---
const string LexCorsPolicy = "LexCors";
var corsOrigins = builder.Configuration.GetValue<string>("Cors:AllowedOrigins")
    ?.Split(',', StringSplitOptions.RemoveEmptyEntries)
    .Select(o => o.Trim())
    .ToArray()
    ?? new[] { "http://localhost:3000" };

builder.Services.AddCors(options =>
{
    options.AddPolicy(LexCorsPolicy, policy =>
    {
        policy.WithOrigins(corsOrigins)
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

// --- Autenticacion JWT Bearer ---
var jwt = builder.Configuration.GetSection("Jwt");
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = jwt["Issuer"],
            ValidAudience = jwt["Audience"],
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt["Key"]!))
        };
    });
builder.Services.AddAuthorization();

// --- Controllers (enums como string en el JSON) ---
builder.Services.AddControllers()
    .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));

// --- Swagger / OpenAPI con soporte de JWT (boton Authorize) ---
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.SwaggerDoc("v1", new OpenApiInfo { Title = "LEX API", Version = "v1" });

    var scheme = new OpenApiSecurityScheme
    {
        Name = "Authorization",
        Type = SecuritySchemeType.Http,
        Scheme = "bearer",
        BearerFormat = "JWT",
        In = ParameterLocation.Header,
        Description = "Pegá solo el token JWT (sin el prefijo 'Bearer ').",
        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" }
    };
    options.AddSecurityDefinition("Bearer", scheme);
    options.AddSecurityRequirement(new OpenApiSecurityRequirement { [scheme] = Array.Empty<string>() });
});

var app = builder.Build();

// --- Base de datos: aplica migraciones (crea lex.db si no existe) y siembra datos base ---
using (var scope = app.Services.CreateScope())
{
    var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
    var lex = scope.ServiceProvider.GetRequiredService<IOptions<Lex.Api.Common.LexOptions>>().Value;
    await db.Database.MigrateAsync();
    await DbSeeder.SeedAsync(db, lex.AdminEmail, lex.AdminPassword);
}

// Red de seguridad ante errores: traduce excepciones a 400/403/404/401 con mensaje claro.
app.UseMiddleware<ExceptionHandlingMiddleware>();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors(LexCorsPolicy);

app.UseAuthentication();
app.UseAuthorization();

app.MapControllers();

app.Run();

// Expone la clase generada por los top-level statements para WebApplicationFactory<Program>
// en los tests de integracion (tests/Lex.Api.Tests).
public partial class Program { }
