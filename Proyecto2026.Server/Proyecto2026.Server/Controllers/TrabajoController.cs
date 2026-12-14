using Microsoft.AspNetCore.Mvc;
using Proyecto2026.BD.Datos.Entity;
using Proyecto2026.Repositorio.Repositorios;
using Proyecto2026.Shared.DTO;

namespace Proyecto2026.Server.Controllers // Ajusta al namespace de tus Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class TrabajosController : ControllerBase
    {
        private readonly ITrabajoRepositorio _repositorio;
        private readonly IClienteRepositorio _clienteRepositorio;
        private readonly IPagoRepositorio1 _pagoRepositorio;
        private readonly IWebHostEnvironment _env;

        public TrabajosController(
            ITrabajoRepositorio repositorio,
            IClienteRepositorio clienteRepositorio,
            IPagoRepositorio1 pagoRepositorio,
            IWebHostEnvironment env)
        {
            _repositorio = repositorio;
            _clienteRepositorio = clienteRepositorio;
            _pagoRepositorio = pagoRepositorio;
            _env = env;
        }

        // GET: api/trabajos
        [HttpGet]
        public async Task<ActionResult<List<Trabajo>>> GetAll()
        {
            var trabajos = await _repositorio.ObtenerTodosConRelacionesAsync();
            return Ok(trabajos);
        }

        // GET: api/trabajos/5
        [HttpGet("{id:int}")]
        public async Task<ActionResult<Trabajo>> GetById(int id)
        {
            var trabajo = await _repositorio.ObtenerPorIdConRelacionesAsync(id);
            if (trabajo == null)
                return NotFound($"No se encontró el trabajo con ID {id}.");

            return Ok(trabajo);
        }

        // GET: api/trabajos/cliente/2
        [HttpGet("cliente/{clienteId:int}")]
        public async Task<ActionResult<List<Trabajo>>> GetPorCliente(int clienteId)
        {
            var trabajos = await _repositorio.ObtenerPorClienteIdAsync(clienteId);
            return Ok(trabajos);
        }

        // GET: api/trabajos/finalizados
        [HttpGet("finalizados")]
        public async Task<ActionResult<List<Trabajo>>> GetFinalizados()
        {
            var trabajos = await _repositorio.ObtenerTrabajosFinalizadosAsync();
            return Ok(trabajos);
        }

        // POST: api/trabajos
        [HttpPost]
        public async Task<ActionResult<Trabajo>> Post([FromBody] TrabajoFormDTO dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (string.IsNullOrWhiteSpace(dto.NombreObra))
                return BadRequest("El nombre de la obra es obligatorio.");

            if (dto.FechaFin.HasValue && dto.FechaFin.Value.Date < dto.FechaInicio.Date)
                return BadRequest("La fecha de fin no puede ser anterior a la fecha de inicio.");

            var cliente = await _clienteRepositorio.ObtenerPorIdAsync(dto.ClienteId);
            if (cliente == null)
                return BadRequest($"El cliente con ID {dto.ClienteId} no existe.");

            var trabajo = new Trabajo
            {
                NombreObra = dto.NombreObra.Trim(),
                ClienteId = dto.ClienteId,
                FechaInicio = dto.FechaInicio,
                FechaFin = dto.FechaFin ?? DateTime.MinValue,
                Presupuesto = dto.Presupuesto,
                Planos = dto.Planos ?? string.Empty,
                ReservaId = dto.ReservaId
            };

            var creado = await _repositorio.Insert(trabajo);

            if (creado.Presupuesto > 0)
            {
                cliente.SaldoPendiente += creado.Presupuesto;
                await _clienteRepositorio.Update(cliente);
            }

            var completo = await _repositorio.ObtenerPorIdConRelacionesAsync(creado.Id) ?? creado;
            return CreatedAtAction(nameof(GetById), new { id = creado.Id }, completo);
        }

        // PUT: api/trabajos/5
        [HttpPut("{id:int}")]
        public async Task<ActionResult<Trabajo>> Put(int id, [FromBody] TrabajoFormDTO dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (dto.Id != 0 && id != dto.Id)
                return BadRequest("El ID de la URL no coincide con el ID del trabajo.");

            if (string.IsNullOrWhiteSpace(dto.NombreObra))
                return BadRequest("El nombre de la obra es obligatorio.");

            if (dto.FechaFin.HasValue && dto.FechaFin.Value.Date < dto.FechaInicio.Date)
                return BadRequest("La fecha de fin no puede ser anterior a la fecha de inicio.");

            var trabajoExistente = await _repositorio.ObtenerPorIdAsync(id);
            if (trabajoExistente == null)
                return NotFound($"No se encontró el trabajo con ID {id}.");

            var clienteNuevo = await _clienteRepositorio.ObtenerPorIdAsync(dto.ClienteId);
            if (clienteNuevo == null)
                return BadRequest($"El cliente con ID {dto.ClienteId} no existe.");

            var clienteAnteriorId = trabajoExistente.ClienteId;
            var presupuestoAnterior = trabajoExistente.Presupuesto;

            trabajoExistente.NombreObra = dto.NombreObra.Trim();
            trabajoExistente.ClienteId = dto.ClienteId;
            trabajoExistente.FechaInicio = dto.FechaInicio;
            trabajoExistente.FechaFin = dto.FechaFin ?? DateTime.MinValue;
            trabajoExistente.Presupuesto = dto.Presupuesto;
            trabajoExistente.ReservaId = dto.ReservaId;
            if (dto.Planos != null)
            {
                trabajoExistente.Planos = dto.Planos;
            }

            await _repositorio.Update(trabajoExistente);

            if (clienteAnteriorId == dto.ClienteId)
            {
                var diferencia = dto.Presupuesto - presupuestoAnterior;
                if (diferencia != 0)
                {
                    clienteNuevo.SaldoPendiente = Math.Max(0m, clienteNuevo.SaldoPendiente + diferencia);
                    await _clienteRepositorio.Update(clienteNuevo);
                }
            }
            else
            {
                var clienteAnterior = await _clienteRepositorio.ObtenerPorIdAsync(clienteAnteriorId);
                if (clienteAnterior != null && presupuestoAnterior > 0)
                {
                    clienteAnterior.SaldoPendiente = Math.Max(0m, clienteAnterior.SaldoPendiente - presupuestoAnterior);
                    await _clienteRepositorio.Update(clienteAnterior);
                }
                if (dto.Presupuesto > 0)
                {
                    clienteNuevo.SaldoPendiente += dto.Presupuesto;
                    await _clienteRepositorio.Update(clienteNuevo);
                }
            }

            var completo = await _repositorio.ObtenerPorIdConRelacionesAsync(id) ?? trabajoExistente;
            return Ok(completo);
        }

        // POST: api/trabajos/5/plano (Subir archivo AutoCAD .dwg o .dxf)
        [HttpPost("{id:int}/plano")]
        [RequestSizeLimit(100_000_000)] // Permite planos de hasta 100 MB
        public async Task<ActionResult> SubirPlano(int id, IFormFile archivo)
        {
            if (archivo == null || archivo.Length == 0)
                return BadRequest("Debe seleccionar un archivo de plano.");

            var extension = Path.GetExtension(archivo.FileName).ToLowerInvariant();
            var extensionesPermitidas = new[] { ".dwg", ".dxf", ".pdf", ".jpg", ".jpeg", ".png" };
            if (!extensionesPermitidas.Contains(extension))
                return BadRequest("Formato no válido. Se permiten archivos .dwg, .dxf, .pdf, .jpg o .png.");

            var trabajo = await _repositorio.ObtenerPorIdAsync(id);
            if (trabajo == null)
                return NotFound($"No se encontró el trabajo con ID {id}.");

            // Guardar fuera de wwwroot para evitar reinicios de dotnet watch / Hot Reload al subir archivos
            var carpetaPlanos = Path.Combine(_env.ContentRootPath, "App_Data", "planos");
            if (!Directory.Exists(carpetaPlanos))
                Directory.CreateDirectory(carpetaPlanos);

            // Si ya tenía un plano cargado previamente, elimina el archivo anterior
            if (!string.IsNullOrEmpty(trabajo.Planos))
            {
                var rutaAnterior = ResolverRutaPlano(trabajo.Planos);
                if (rutaAnterior != null && System.IO.File.Exists(rutaAnterior))
                    System.IO.File.Delete(rutaAnterior);
            }

            var nombreArchivo = $"trabajo_{id}_{Guid.NewGuid()}{extension}";
            var rutaCompleta = Path.Combine(carpetaPlanos, nombreArchivo);

            using (var stream = new FileStream(rutaCompleta, FileMode.Create))
            {
                await archivo.CopyToAsync(stream);
            }

            trabajo.Planos = nombreArchivo;
            await _repositorio.Update(trabajo);

            return Ok(new
            {
                mensaje = "Plano subido correctamente.",
                ruta = trabajo.Planos
            });
        }

        // GET: api/trabajos/5/plano (Descargar archivo AutoCAD .dwg o .dxf)
        [HttpGet("{id:int}/plano")]
        public async Task<ActionResult> DescargarPlano(int id)
        {
            var trabajo = await _repositorio.ObtenerPorIdAsync(id);
            if (trabajo == null)
                return NotFound($"No se encontró el trabajo con ID {id}.");

            if (string.IsNullOrWhiteSpace(trabajo.Planos))
                return NotFound("Este trabajo no tiene un plano cargado.");

            var rutaCompleta = ResolverRutaPlano(trabajo.Planos);
            if (rutaCompleta == null || !System.IO.File.Exists(rutaCompleta))
                return NotFound("El archivo del plano no se encuentra en el servidor.");

            var extension = Path.GetExtension(rutaCompleta).ToLowerInvariant();
            var nombreLimpio = string.Concat(trabajo.NombreObra.Split(Path.GetInvalidFileNameChars())).Trim();
            if (string.IsNullOrWhiteSpace(nombreLimpio))
                nombreLimpio = $"trabajo_{id}";

            var nombreDescarga = $"{nombreLimpio}{extension}";
            return PhysicalFile(rutaCompleta, "application/octet-stream", nombreDescarga);
        }

        // DELETE: api/trabajos/5
        [HttpDelete("{id:int}")]
        public async Task<ActionResult> Delete(int id)
        {
            var trabajo = await _repositorio.ObtenerPorIdAsync(id);
            if (trabajo == null)
                return NotFound($"No se encontró el trabajo con ID {id}.");

            var pagosAsociados = (await _pagoRepositorio.Select())
                .Where(p => p.TrabajoId == id)
                .ToList();
            var pagadoDeEsteTrabajo = pagosAsociados.Sum(p => p.MontoAbonado);

            foreach (var p in pagosAsociados)
            {
                p.TrabajoId = null;
                await _pagoRepositorio.Update(p);
            }

            var saldoARestar = Math.Max(0m, trabajo.Presupuesto - pagadoDeEsteTrabajo);
            if (saldoARestar > 0)
            {
                var cliente = await _clienteRepositorio.ObtenerPorIdAsync(trabajo.ClienteId);
                if (cliente != null)
                {
                    cliente.SaldoPendiente = Math.Max(0m, cliente.SaldoPendiente - saldoARestar);
                    await _clienteRepositorio.Update(cliente);
                }
            }

            if (!string.IsNullOrEmpty(trabajo.Planos))
            {
                var rutaPlano = ResolverRutaPlano(trabajo.Planos);
                if (rutaPlano != null && System.IO.File.Exists(rutaPlano))
                    System.IO.File.Delete(rutaPlano);
            }

            var eliminado = await _repositorio.Delete(id);
            if (!eliminado)
                return NotFound($"No se encontró el trabajo con ID {id}.");

            return NoContent();
        }

        private string? ResolverRutaPlano(string valorPlanos)
        {
            var nombreArchivo = Path.GetFileName(valorPlanos.TrimStart('/'));
            if (string.IsNullOrWhiteSpace(nombreArchivo))
                return null;

            var rutaAppData = Path.Combine(_env.ContentRootPath, "App_Data", "planos", nombreArchivo);
            if (System.IO.File.Exists(rutaAppData))
                return rutaAppData;

            var webRoot = _env.WebRootPath ?? Path.Combine(_env.ContentRootPath, "wwwroot");
            var rutaWwwroot = Path.Combine(webRoot, valorPlanos.TrimStart('/'));
            if (System.IO.File.Exists(rutaWwwroot))
                return rutaWwwroot;

            return rutaAppData;
        }
    }
}
