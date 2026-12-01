using Lex.Api.Common;
using Lex.Api.Data;
using Lex.Api.Domain.Entities;
using Lex.Api.Domain.Enums;
using Lex.Api.Features.Colas.Emparejamientos;
using Lex.Api.Features.Colas.Sanciones;
using Lex.Api.Features.Materias;
using Lex.Api.Features.Servicios.Shared;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace Lex.Api.Features.Colas.Motor;

// Implementacion real de IProcesadorCanal (ticket 05). El nombre de carpeta/namespace es
// "Motor" y no "Emparejamiento": Domain.Entities.Emparejamiento ya existe, y pararse en un
// namespace con el mismo nombre que ese tipo hace que el nombre simple "Emparejamiento"
// resuelva primero al namespace (CS0118) antes que al tipo importado por using. Se evita
// el choque en vez de pelear contra el compilador.
//
// No llama SaveChangesAsync. Las operaciones de EntradaService y de EmparejamientoService
// (ticket 06) que lo invocan llaman _db.SaveChangesAsync() una sola vez DESPUES de este
// metodo, y son ellas las que ya saben traducir una violacion de indice unico a 400 (ver
// GuardarCambiosAsync en cada una). Si este metodo hiciera su propio SaveChanges primero,
// una violacion que le corresponde a ESE catch (ej. dos anotaciones simultaneas del mismo
// estudiante) escaparia sin traducir: ocurriria aca, antes de que el try/catch del llamador
// llegue a ejecutarse. Por eso, al resolver el vencimiento de un Emparejamiento (mas abajo),
// usa IPlantonService.RegistrarSinGuardarAsync y nunca RegistrarAsync (ese ultimo SI guarda
// por su cuenta, y volveria a abrir el mismo problema).
//
// Por el mismo motivo, nunca hace su propio SELECT con .Include(e => e.Franjas): el
// EntradaCola que esta siendo agregado o modificado por el llamador en esta misma
// transaccion (no guardado todavia) tiene que verse reflejado en el emparejamiento, y un
// Include sobre una entidad ya trackeada puede pisar una coleccion de navegacion que el
// llamador acaba de reasignar en memoria. En cambio: la entrada agregada (Added) se toma
// directo del ChangeTracker, y las franjas de cualquier entrada se leen de su propiedad
// .Franjas si ya esta poblada (siempre lo esta para la entrada que toco el llamador) o si
// no, de una consulta AsNoTracking aparte (ver FranjasDe).
public class ProcesadorCanal : IProcesadorCanal
{
    private static readonly EstadoPracticaClinica[] EstadosOcupanPractica =
        { EstadoPracticaClinica.Publicada, EstadoPracticaClinica.Cubierta, EstadoPracticaClinica.Realizada };

    private static readonly EstadoEmparejamiento[] EstadosVivoEmparejamiento =
        { EstadoEmparejamiento.PendienteAceptacion, EstadoEmparejamiento.Confirmado };

    // "Candidatos cada 30 minutos" (especificacion de emparejamiento): grilla fija anclada
    // a medianoche local, no a la hora de inicio de ninguna franja. Mismo resultado sin
    // importar el orden en que se evaluen los pares: determinista.
    private const int MinutosGrilla = 30;
    private const int MinutosPorDia = 24 * 60;

    private readonly IReloj _reloj;
    private readonly ColasOptions _opciones;
    private readonly IPlantonService _plantones;
    private readonly IServicioPublicacionValidator _validadorEstudiante;
    private readonly IMateriaHabilitadaValidator _validadorMateria;

    public ProcesadorCanal(
        IReloj reloj,
        IOptions<ColasOptions> opciones,
        IPlantonService plantones,
        IServicioPublicacionValidator validadorEstudiante,
        IMateriaHabilitadaValidator validadorMateria)
    {
        _reloj = reloj;
        _opciones = opciones.Value;
        _plantones = plantones;
        _validadorEstudiante = validadorEstudiante;
        _validadorMateria = validadorMateria;
    }

    public async Task ProcesarAsync(AppDbContext db, int canalId)
    {
        var ahora = DateTime.SpecifyKind(_reloj.AhoraUtc, DateTimeKind.Utc);

        var canal = await db.CanalesPractica.AsNoTracking().FirstAsync(c => c.Id == canalId);

        // --- Vencimientos de Emparejamiento (ticket 06): propuestas sin aceptar a tiempo y
        // confirmados sin reconfirmar a tiempo. Van ANTES de cargar las entradas: una caida
        // puede devolver una entrada a Esperando, y el resto de este metodo tiene que verla
        // asi (misma instancia trackeada, por el identity map de EF: ver CargarEntradasAsync).
        await ResolverVencimientosEmparejamientoAsync(db, canalId, ahora);

        var entradas = await CargarEntradasAsync(db, canalId);

        // --- Vencimientos de entradas: Esperando + VenceEn pasado -> Cancelada.
        foreach (var entrada in entradas)
        {
            if (entrada.Estado == EstadoEntradaCola.Esperando && entrada.VenceEn <= ahora)
                entrada.Estado = EstadoEntradaCola.Cancelada;
        }

        var esperando = entradas
            .Where(e => e.Estado == EstadoEntradaCola.Esperando)
            .OrderBy(e => e.FechaIngreso)
            .ThenBy(e => e.Id)
            .ToList();

        if (esperando.Count == 0)
            return;

        var franjasPersistidas = await CargarFranjasPersistidasAsync(db, canalId);

        // Caches validos solo durante esta corrida: evitan repetir la misma consulta de
        // habilitacion/suspension/ocupados para la misma persona contra varios candidatos.
        var cacheHabilitado = new Dictionary<int, bool>();
        var cacheSuspendido = new Dictionary<int, bool>();
        var cacheOcupadosEstudiante = new Dictionary<int, List<IntervaloOcupado>>();
        var cacheOcupadosPaciente = new Dictionary<int, List<IntervaloOcupado>>();

        var emparejadas = new HashSet<int>();

        // "Tomar la mas antigua sin pareja, buscar en el lado opuesto por antiguedad la
        // primera con horario en comun." Si no hay, sigue esperando y NO traba a las demas:
        // el foreach exterior sigue con la siguiente entrada del pool, no se detiene.
        foreach (var entrada in esperando)
        {
            if (emparejadas.Contains(entrada.Id))
                continue;

            var ladoOpuesto = entrada.Lado == LadoEntradaCola.Estudiante
                ? LadoEntradaCola.Paciente
                : LadoEntradaCola.Estudiante;

            foreach (var candidata in esperando)
            {
                if (candidata.Lado != ladoOpuesto || emparejadas.Contains(candidata.Id))
                    continue;

                var entradaEstudiante = entrada.Lado == LadoEntradaCola.Estudiante ? entrada : candidata;
                var entradaPaciente = entrada.Lado == LadoEntradaCola.Estudiante ? candidata : entrada;

                var horarioPropuesto = await BuscarHorarioComunAsync(
                    db, canal, entradaEstudiante, entradaPaciente, ahora, franjasPersistidas,
                    cacheHabilitado, cacheSuspendido, cacheOcupadosEstudiante, cacheOcupadosPaciente);

                if (horarioPropuesto is not DateTime fechaHoraPropuesta)
                    continue;

                db.Emparejamientos.Add(new Emparejamiento
                {
                    EntradaEstudianteId = entradaEstudiante.Id,
                    EntradaPacienteId = entradaPaciente.Id,
                    FechaPropuesta = ahora,
                    FechaHoraPropuesta = fechaHoraPropuesta,
                    VenceAceptacionEn = ahora.AddHours(_opciones.PlazoAceptacionHoras),
                    Estado = EstadoEmparejamiento.PendienteAceptacion
                });

                entradaEstudiante.Estado = EstadoEntradaCola.EnPropuesta;
                entradaPaciente.Estado = EstadoEntradaCola.EnPropuesta;

                emparejadas.Add(entradaEstudiante.Id);
                emparejadas.Add(entradaPaciente.Id);
                break;
            }
        }
    }

    // --- Vencimientos de Emparejamiento (ticket 06) ---------------------------------------

    // Propuestas (PendienteAceptacion) con el plazo de aceptacion vencido, y confirmados
    // (Confirmado) con la reconfirmacion vencida: caen por CaidaEmparejamiento, que decide
    // quien recibe el planton y quien vuelve a Esperando a partir de quien SI llego a
    // aceptar/reconfirmar. Nunca hace su propio SaveChanges (ver el comentario grande de la
    // clase): usa IPlantonService.RegistrarSinGuardarAsync para eso mismo.
    private async Task ResolverVencimientosEmparejamientoAsync(AppDbContext db, int canalId, DateTime ahora)
    {
        var vivos = await db.Emparejamientos
            .Include(e => e.EntradaEstudiante)
            .Include(e => e.EntradaPaciente)
            .Where(e => e.EntradaEstudiante.CanalId == canalId)
            .Where(e => e.Estado == EstadoEmparejamiento.PendienteAceptacion || e.Estado == EstadoEmparejamiento.Confirmado)
            .ToListAsync();

        foreach (var emp in vivos)
        {
            if (emp.Estado == EstadoEmparejamiento.PendienteAceptacion && emp.VenceAceptacionEn <= ahora)
            {
                await CaidaEmparejamiento.AplicarAsync(
                    db, _plantones, emp, MotivoCaidaEmparejamiento.NoAceptado,
                    CaidaEmparejamiento.PorAceptacionVencida(emp), ahora);
            }
            else if (emp.Estado == EstadoEmparejamiento.Confirmado
                     && emp.ReconfirmarHasta is DateTime limiteReconfirmacion
                     && limiteReconfirmacion <= ahora
                     && !(emp.ReconfirmadoEstudianteEn is not null && emp.ReconfirmadoPacienteEn is not null))
            {
                // Si las dos partes ya reconfirmaron a tiempo, el vencimiento de la ventana NO
                // lo hace caer (fix, ticket 07): sigue Confirmado hasta que el estudiante
                // registre la asistencia (PracticaService la pasa a Realizado) o alguien
                // cancele. Sin este guard, el solo paso del tiempo -con las dos reconfirmaciones
                // ya hechas- revienta PorReconfirmacionVencida la proxima vez que algo toque el
                // canal, porque esa funcion asume (con razon, salvo por este caso) que un
                // Confirmado vencido tiene a alguien sin reconfirmar.
                await CaidaEmparejamiento.AplicarAsync(
                    db, _plantones, emp, MotivoCaidaEmparejamiento.NoReconfirmo,
                    CaidaEmparejamiento.PorReconfirmacionVencida(emp), ahora);
            }
        }
    }

    // --- Compatibilidad entre dos entradas -----------------------------------------------

    private async Task<DateTime?> BuscarHorarioComunAsync(
        AppDbContext db,
        CanalPractica canal,
        EntradaCola entradaEstudiante,
        EntradaCola entradaPaciente,
        DateTime ahora,
        Dictionary<int, List<FranjaEntrada>> franjasPersistidas,
        Dictionary<int, bool> cacheHabilitado,
        Dictionary<int, bool> cacheSuspendido,
        Dictionary<int, List<IntervaloOcupado>> cacheOcupadosEstudiante,
        Dictionary<int, List<IntervaloOcupado>> cacheOcupadosPaciente)
    {
        var estudianteId = entradaEstudiante.EstudianteId!.Value;
        var clienteId = entradaPaciente.ClienteId!.Value;
        var pacienteId = entradaPaciente.PacienteId!.Value;

        // No son del mismo usuario: el paciente no es de ese estudiante (mismo criterio que
        // "no podes inscribirte en tu propia practica").
        if (estudianteId == clienteId)
            return null;

        if (await EstaSuspendidoCacheadoAsync(estudianteId, canal.Id, cacheSuspendido))
            return null;
        if (await EstaSuspendidoCacheadoAsync(clienteId, canal.Id, cacheSuspendido))
            return null;

        // El estudiante sigue habilitado para la materia: se re-chequea al emparejar, no
        // solo al anotarse (puede haber perdido la verificacion o bajado de año en el medio).
        if (!await SigueHabilitadoCacheadoAsync(estudianteId, canal.MateriaId, cacheHabilitado))
            return null;

        var franjasEstudiante = FranjasDe(entradaEstudiante, franjasPersistidas);
        var franjasPaciente = FranjasDe(entradaPaciente, franjasPersistidas);

        var solapesPorDia = SolapesPorDia(franjasEstudiante, franjasPaciente, canal.DuracionMinutos);
        if (solapesPorDia.Count == 0)
            return null;

        var ocupadosEstudiante = await ObtenerOcupadosEstudianteAsync(db, estudianteId, cacheOcupadosEstudiante);
        var ocupadosPaciente = await ObtenerOcupadosPacienteAsync(db, pacienteId, cacheOcupadosPaciente);

        var ventanaInicio = ahora.AddHours(_opciones.AnticipacionMinimaHoras);
        var ventanaFin = ventanaInicio.AddDays(_opciones.HorizonteBusquedaDias);

        var desde = DateOnly.FromDateTime(HorarioArgentina.AHoraLocal(ventanaInicio));
        var hasta = DateOnly.FromDateTime(HorarioArgentina.AHoraLocal(ventanaFin));

        for (var dia = desde; dia <= hasta; dia = dia.AddDays(1))
        {
            if (!solapesPorDia.TryGetValue(HorarioArgentina.DiaSemanaDe(dia), out var intervalos))
                continue;

            var medianocheUtc = HorarioArgentina.InicioDelDiaUtc(dia);

            for (var minuto = 0; minuto + canal.DuracionMinutos <= MinutosPorDia; minuto += MinutosGrilla)
            {
                var minutoFin = minuto + canal.DuracionMinutos;

                if (!intervalos.Any(iv => iv.Inicio <= minuto && minutoFin <= iv.Fin))
                    continue;

                var inicio = medianocheUtc.AddMinutes(minuto);

                // Nunca antes de la anticipacion minima ni en o despues del horizonte.
                if (inicio < ventanaInicio || inicio >= ventanaFin)
                    continue;

                var fin = inicio.AddMinutes(canal.DuracionMinutos);

                if (ocupadosEstudiante.Any(o => o.Inicio < fin && inicio < o.Fin))
                    continue;
                if (ocupadosPaciente.Any(o => o.Inicio < fin && inicio < o.Fin))
                    continue;

                return inicio;
            }
        }

        return null;
    }

    private async Task<bool> EstaSuspendidoCacheadoAsync(int usuarioId, int canalId, Dictionary<int, bool> cache)
    {
        if (cache.TryGetValue(usuarioId, out var valor))
            return valor;

        valor = await _plantones.EstaSuspendidoAsync(usuarioId, canalId) is not null;
        cache[usuarioId] = valor;
        return valor;
    }

    private async Task<bool> SigueHabilitadoCacheadoAsync(int estudianteId, int materiaId, Dictionary<int, bool> cache)
    {
        if (cache.TryGetValue(estudianteId, out var valor))
            return valor;

        try
        {
            var estudianteHabilitado = await _validadorEstudiante.ValidarEstudianteAsync(estudianteId);
            await _validadorMateria.ValidarAsync(estudianteHabilitado, materiaId, "emparejarte en el canal de");
            valor = true;
        }
        catch (BadRequestException)
        {
            // Dejo de estar habilitado (perdio la verificacion, bajo de año, etc.): no se
            // empareja, pero no rompe el procesamiento del resto del canal.
            valor = false;
        }

        cache[estudianteId] = valor;
        return valor;
    }

    // --- Horario libre en comun: franjas semanales -----------------------------------------

    // Interseccion, dia por dia, de las franjas de ambas entradas, en minutos desde
    // medianoche local. Solo quedan los solapes que alcanzan para la duracion del canal.
    private static Dictionary<DiaSemana, List<Intervalo>> SolapesPorDia(
        IReadOnlyList<FranjaEntrada> franjasEstudiante, IReadOnlyList<FranjaEntrada> franjasPaciente, int duracionCanal)
    {
        var resultado = new Dictionary<DiaSemana, List<Intervalo>>();

        foreach (var dia in franjasEstudiante.Select(f => f.DiaSemana).Distinct())
        {
            var deEstudiante = franjasEstudiante.Where(f => f.DiaSemana == dia);
            var dePaciente = franjasPaciente.Where(f => f.DiaSemana == dia);

            List<Intervalo>? solapes = null;
            foreach (var a in deEstudiante)
            {
                var inicioA = HorarioArgentina.MinutosDeDia(a.HoraInicio);
                var finA = HorarioArgentina.MinutosDeDia(a.HoraFin);

                foreach (var b in dePaciente)
                {
                    var inicioB = HorarioArgentina.MinutosDeDia(b.HoraInicio);
                    var finB = HorarioArgentina.MinutosDeDia(b.HoraFin);

                    var inicio = Math.Max(inicioA, inicioB);
                    var fin = Math.Min(finA, finB);
                    if (fin - inicio < duracionCanal)
                        continue;

                    (solapes ??= new List<Intervalo>()).Add(new Intervalo(inicio, fin));
                }
            }

            if (solapes is { Count: > 0 })
                resultado[dia] = solapes;
        }

        return resultado;
    }

    // Minutos desde medianoche local, no instantes UTC: se usa solo para la interseccion de
    // franjas semanales (que son locales), antes de convertir el candidato elegido a UTC.
    private readonly record struct Intervalo(int Inicio, int Fin);

    private static List<FranjaEntrada> FranjasDe(EntradaCola entrada, Dictionary<int, List<FranjaEntrada>> franjasPersistidas) =>
        entrada.Franjas.Count > 0
            ? entrada.Franjas.ToList()
            : franjasPersistidas.GetValueOrDefault(entrada.Id, new List<FranjaEntrada>());

    // --- Ocupados: para descartar un candidato que choca con un compromiso existente ------

    private readonly record struct IntervaloOcupado(DateTime Inicio, DateTime Fin);

    private static async Task<List<IntervaloOcupado>> ObtenerOcupadosEstudianteAsync(
        AppDbContext db, int estudianteId, Dictionary<int, List<IntervaloOcupado>> cache)
    {
        if (cache.TryGetValue(estudianteId, out var cacheado))
            return cacheado;

        var practicas = await db.PracticasClinicas.AsNoTracking()
            .Where(p => p.EstudianteId == estudianteId && EstadosOcupanPractica.Contains(p.Estado))
            .Select(p => new { p.FechaHoraInicio, p.DuracionMinutos })
            .ToListAsync();

        var emparejamientosVivos = await db.Emparejamientos.AsNoTracking()
            .Where(e => EstadosVivoEmparejamiento.Contains(e.Estado) && e.EntradaEstudiante.EstudianteId == estudianteId)
            .Select(e => new { e.FechaHoraPropuesta, e.EntradaEstudiante.Canal.DuracionMinutos })
            .ToListAsync();

        var ocupados = practicas
            .Select(p => new IntervaloOcupado(p.FechaHoraInicio, p.FechaHoraInicio.AddMinutes(p.DuracionMinutos)))
            .Concat(emparejamientosVivos.Select(e =>
                new IntervaloOcupado(e.FechaHoraPropuesta, e.FechaHoraPropuesta.AddMinutes(e.DuracionMinutos))))
            .ToList();

        cache[estudianteId] = ocupados;
        return ocupados;
    }

    private static async Task<List<IntervaloOcupado>> ObtenerOcupadosPacienteAsync(
        AppDbContext db, int pacienteId, Dictionary<int, List<IntervaloOcupado>> cache)
    {
        if (cache.TryGetValue(pacienteId, out var cacheado))
            return cacheado;

        var practicas = await db.InscripcionesPractica.AsNoTracking()
            .Where(i => i.PacienteId == pacienteId
                     && i.Estado != EstadoInscripcionPractica.Cancelada
                     && EstadosOcupanPractica.Contains(i.PracticaClinica.Estado))
            .Select(i => new { i.PracticaClinica.FechaHoraInicio, i.PracticaClinica.DuracionMinutos })
            .ToListAsync();

        var emparejamientosVivos = await db.Emparejamientos.AsNoTracking()
            .Where(e => EstadosVivoEmparejamiento.Contains(e.Estado) && e.EntradaPaciente.PacienteId == pacienteId)
            .Select(e => new { e.FechaHoraPropuesta, e.EntradaPaciente.Canal.DuracionMinutos })
            .ToListAsync();

        var ocupados = practicas
            .Select(p => new IntervaloOcupado(p.FechaHoraInicio, p.FechaHoraInicio.AddMinutes(p.DuracionMinutos)))
            .Concat(emparejamientosVivos.Select(e =>
                new IntervaloOcupado(e.FechaHoraPropuesta, e.FechaHoraPropuesta.AddMinutes(e.DuracionMinutos))))
            .ToList();

        cache[pacienteId] = ocupados;
        return ocupados;
    }

    // --- Entradas de la cola: estado persistido + pendiente en el ChangeTracker -----------

    // Combina lo que ya esta en la base con lo que el llamador agrego en esta misma
    // transaccion y todavia no guardo (Added: una entrada Added no existe como fila todavia,
    // una consulta SQL nunca la va a devolver). Para una entrada YA trackeada que el
    // llamador modifico (Estado, Franjas), la consulta de abajo la identity-resuelve a la
    // MISMA instancia en memoria: no se pisa nada porque no se le pide ningun Include.
    private static async Task<List<EntradaCola>> CargarEntradasAsync(AppDbContext db, int canalId)
    {
        var persistidas = await db.EntradasCola
            .Where(e => e.CanalId == canalId)
            .ToListAsync();

        var agregadas = db.ChangeTracker.Entries<EntradaCola>()
            .Where(e => e.State == EntityState.Added && e.Entity.CanalId == canalId)
            .Select(e => e.Entity);

        return persistidas.Concat(agregadas).ToList();
    }

    private static async Task<Dictionary<int, List<FranjaEntrada>>> CargarFranjasPersistidasAsync(AppDbContext db, int canalId)
    {
        var franjas = await db.FranjasEntrada.AsNoTracking()
            .Where(f => f.Entrada.CanalId == canalId)
            .ToListAsync();

        return franjas.GroupBy(f => f.EntradaId).ToDictionary(g => g.Key, g => g.ToList());
    }
}
