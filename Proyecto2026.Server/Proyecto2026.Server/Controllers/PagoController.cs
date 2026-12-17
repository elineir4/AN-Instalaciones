using Microsoft.AspNetCore.Mvc;
using Proyecto2026.BD.Datos.Entity;
using Proyecto2026.Repositorio.Repositorios;
using Proyecto2026.Server.Reportes;
using Proyecto2026.Shared.DTO;

namespace Proyecto2026.Server.Controllers;


[ApiController]
[Route("api/pagos")]
public class PagoController : ControllerBase
{
    private readonly IPagoRepositorio1 repositorio;
    private readonly ITrabajoRepositorio trabajoRepositorio;
    private readonly IClienteRepositorio clienteRepositorio;

    public PagoController(
        IPagoRepositorio1 repositorio,
        ITrabajoRepositorio trabajoRepositorio,
        IClienteRepositorio clienteRepositorio)
    {
        this.repositorio = repositorio;
        this.trabajoRepositorio = trabajoRepositorio;
        this.clienteRepositorio = clienteRepositorio;
    }

    [HttpGet("saldospendientes")]
    public async Task<ActionResult> SaldosPendientes()
    {
        var clientes = await repositorio.ClientesSaldoPendiente();
        var pagos = await repositorio.Select();
        var trabajos = await trabajoRepositorio.Select();

        var ultimoPagoPorCliente = pagos
            .GroupBy(p => p.ClienteId)
            .ToDictionary(g => g.Key, g => g.Max(p => p.FechaPago));

        var primerTrabajoPorCliente = trabajos
            .Where(t => t.FechaInicio > DateTime.MinValue)
            .GroupBy(t => t.ClienteId)
            .ToDictionary(g => g.Key, g => g.Min(t => t.FechaInicio));

        var hoy = DateTime.Today;

        var resultado = clientes.Select(c =>
        {
            ultimoPagoPorCliente.TryGetValue(c.Id, out var ultimoPago);
            var tieneUltimoPago = ultimoPago != default;

            primerTrabajoPorCliente.TryGetValue(c.Id, out var primerTrabajo);
            var tienePrimerTrabajo = primerTrabajo != default;

            DateTime? fechaReferencia = tieneUltimoPago
                ? ultimoPago
                : (tienePrimerTrabajo ? primerTrabajo : null);

            DateTime? fechaProximoPago = fechaReferencia?.Date.AddDays(7);
            int diasDesdeRef = fechaReferencia.HasValue
                ? Math.Max(0, (hoy - fechaReferencia.Value.Date).Days)
                : 0;

            int semanasAtraso = diasDesdeRef > 7 ? (diasDesdeRef - 1) / 7 : 0;
            string estadoSemanal;
            if (semanasAtraso >= 1)
            {
                estadoSemanal = semanasAtraso == 1 ? "Se pasó 1 semana" : $"Se pasó {semanasAtraso} semanas";
            }
            else if (fechaReferencia.HasValue && diasDesdeRef >= 5)
            {
                estadoSemanal = "Vence esta semana";
            }
            else
            {
                estadoSemanal = "Al día";
            }

            return new
            {
                c.Id,
                c.Nombre,
                c.Apellido,
                c.Telefono,
                c.Email,
                c.SaldoPendiente,
                UltimoPagoFecha = tieneUltimoPago ? ultimoPago : (DateTime?)null,
                FechaProximoPago = fechaProximoPago,
                DiasSinPagar = diasDesdeRef,
                SemanasAtraso = semanasAtraso,
                EstadoSemanal = estadoSemanal
            };
        }).ToList();

        return Ok(resultado);
    }

    [HttpGet("cobrados-semana")]
    public async Task<ActionResult> CobradosSemana()
    {
        var hoy = DateTime.Today;
        var diff = (7 + (hoy.DayOfWeek - DayOfWeek.Monday)) % 7;
        var inicioSemana = hoy.AddDays(-diff).Date;

        var pagos = await repositorio.Select();
        var pagosSemana = pagos.Where(p => p.FechaPago >= inicioSemana).ToList();

        return Ok(new
        {
            Total = pagosSemana.Sum(p => p.MontoAbonado),
            Cantidad = pagosSemana.Count
        });
    }

    [HttpGet("cobrados-semana/detalle")]
    public async Task<ActionResult> CobradosSemanaDetalle()
    {
        var hoy = DateTime.Today;
        var diff = (7 + (hoy.DayOfWeek - DayOfWeek.Monday)) % 7;
        var inicioSemana = hoy.AddDays(-diff).Date;

        var pagos = await repositorio.Select();
        var pagosSemana = pagos
            .Where(p => p.FechaPago >= inicioSemana)
            .OrderByDescending(p => p.FechaPago)
            .ToList();

        var trabajos = await trabajoRepositorio.Select();
        var obraPorId = trabajos.ToDictionary(t => t.Id, t => t.NombreObra);

        var nombrePorCliente = new Dictionary<int, string>();
        foreach (var clienteId in pagosSemana.Select(p => p.ClienteId).Distinct())
        {
            var cliente = await repositorio.ObtenerClienteId(clienteId);
            nombrePorCliente[clienteId] = cliente != null
                ? $"{cliente.Nombre} {cliente.Apellido}".Trim()
                : $"Cliente #{clienteId}";
        }

        var resultado = pagosSemana.Select(p => new
        {
            p.Id,
            p.ClienteId,
            NombreCliente = nombrePorCliente[p.ClienteId],
            p.FechaPago,
            Monto = p.MontoAbonado,
            MedioPago = string.IsNullOrWhiteSpace(p.MedioPago) ? "Efectivo" : p.MedioPago,
            Obra = p.TrabajoId.HasValue && obraPorId.TryGetValue(p.TrabajoId.Value, out var obra)
                ? obra
                : "Pago general"
        });

        return Ok(resultado);
    }

    [HttpGet("cobrados-por-mes")]
    public async Task<ActionResult> CobradosPorMes([FromQuery] int? anio)
    {
        var anioConsulta = anio ?? DateTime.Today.Year;
        var pagos = await repositorio.Select();

        var pagosDelAnio = pagos
            .Where(p => p.FechaPago.Year == anioConsulta)
            .GroupBy(p => p.FechaPago.Month)
            .ToDictionary(g => g.Key, g => new
            {
                Total = g.Sum(p => p.MontoAbonado),
                Cantidad = g.Count()
            });

        var resultado = Enumerable.Range(1, 12).Select(mes => new
        {
            Mes = mes,
            Total = pagosDelAnio.TryGetValue(mes, out var datos) ? datos.Total : 0m,
            Cantidad = pagosDelAnio.TryGetValue(mes, out var datos2) ? datos2.Cantidad : 0
        }).ToList();

        return Ok(resultado);
    }

    [HttpGet("resumen-trabajos")]
    public async Task<ActionResult<Dictionary<int, decimal>>> ResumenPorTrabajo()
    {
        var pagos = await repositorio.Select();
        var resumen = pagos
            .Where(p => p.TrabajoId.HasValue)
            .GroupBy(p => p.TrabajoId!.Value)
            .ToDictionary(g => g.Key, g => g.Sum(p => p.MontoAbonado));

        return Ok(resumen);
    }

    [HttpGet("cliente/{clienteId}")]
    public async Task<ActionResult> ObtenerCliente(int clienteId)
    {
        var cliente = await repositorio.ObtenerClienteId(clienteId);

        if (cliente == null)
            return NotFound("No se encontro el cliente con ese ID");

        return Ok(cliente);
    }

    [HttpGet("cliente/{clienteId}/historial")]
    public async Task<ActionResult> ObtenerHistorialCliente(int clienteId)
    {
        var cliente = await repositorio.ObtenerClienteId(clienteId);
        if (cliente == null)
            return NotFound("No se encontró el cliente con ese ID.");

        var todosLosPagos = await repositorio.Select();
        var trabajos = await trabajoRepositorio.Select();
        var obraPorId = trabajos.ToDictionary(t => t.Id, t => t.NombreObra);

        var pagosCliente = todosLosPagos
            .Where(p => p.ClienteId == clienteId)
            .OrderByDescending(p => p.FechaPago)
            .ThenByDescending(p => p.Id)
            .Select(p => new
            {
                p.Id,
                p.FechaPago,
                Monto = p.MontoAbonado,
                MedioPago = string.IsNullOrWhiteSpace(p.MedioPago) ? "Efectivo" : p.MedioPago,
                Obra = p.TrabajoId.HasValue && obraPorId.TryGetValue(p.TrabajoId.Value, out var nombreObra)
                    ? nombreObra
                    : "Pago general"
            })
            .ToList();

        return Ok(new
        {
            ClienteId = cliente.Id,
            NombreCliente = $"{cliente.Nombre} {cliente.Apellido}".Trim(),
            cliente.SaldoPendiente,
            TotalAbonado = pagosCliente.Sum(p => p.Monto),
            CantidadPagos = pagosCliente.Count,
            Pagos = pagosCliente
        });
    }

    [HttpGet("cliente/{clienteId}/resumen-pdf")]
    public async Task<ActionResult> DescargarResumenPdfCliente(int clienteId)
    {
        var cliente = await repositorio.ObtenerClienteId(clienteId);
        if (cliente == null)
            return NotFound("No se encontró el cliente con ese ID.");

        var todosLosPagos = await repositorio.Select();
        var trabajos = await trabajoRepositorio.Select();
        var obraPorId = trabajos.ToDictionary(t => t.Id, t => t.NombreObra);

        var itemsPdf = todosLosPagos
            .Where(p => p.ClienteId == clienteId)
            .OrderByDescending(p => p.FechaPago)
            .ThenByDescending(p => p.Id)
            .Select(p => new PagoResumenPdfItem
            {
                FechaPago = p.FechaPago,
                Monto = p.MontoAbonado,
                MedioPago = string.IsNullOrWhiteSpace(p.MedioPago) ? "Efectivo" : p.MedioPago,
                Obra = p.TrabajoId.HasValue && obraPorId.TryGetValue(p.TrabajoId.Value, out var nombreObra)
                    ? nombreObra
                    : "Pago general"
            })
            .ToList();

        string nombreCompleto = $"{cliente.Nombre} {cliente.Apellido}".Trim();
        byte[] pdfBytes = ResumenPagosPdfBuilder.Generar(nombreCompleto, cliente.SaldoPendiente, itemsPdf);

        string nombreLimpio = string.Concat(nombreCompleto
            .Select(ch => char.IsLetterOrDigit(ch) ? ch : '_'))
            .Trim('_');
        if (string.IsNullOrWhiteSpace(nombreLimpio))
            nombreLimpio = $"Cliente_{clienteId}";

        string nombreArchivo = $"Resumen_Pagos_{nombreLimpio}_{DateTime.Now:yyyyMMdd}.pdf";
        return File(pdfBytes, "application/pdf", nombreArchivo);
    }

    [HttpPost("registrar")]
    public async Task<ActionResult> RegistrarPago(PagoDTO dto)
    {
        var cliente = await repositorio.ObtenerClienteId(dto.ClienteId);

        if (cliente == null)
            return NotFound("No se encontró el cliente indicado.");

        if (dto.MontoAbonado     > cliente.SaldoPendiente)
            return BadRequest("El monto ingresado supera el saldo pendiente.");

        if (dto.MontoAbonado <= 0)
            return BadRequest("El monto debe ser mayor a cero.");

        var pago = new Pago
        {
            ClienteId = dto.ClienteId,
            TrabajoId = dto.TrabajoId > 0 ? dto.TrabajoId : null,
            MontoAbonado = dto.MontoAbonado,
            FechaPago = dto.FechaPago > DateTime.MinValue ? dto.FechaPago : DateTime.Now,
            MedioPago = dto.MedioPago
        };

        var pagoRegistrado = await repositorio.RegistrarPago(pago, cliente);

        return Ok(pagoRegistrado);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult> EditarPago(int id, [FromBody] PagoDTO dto)
    {
        var pago = (await repositorio.Select()).FirstOrDefault(p => p.Id == id);
        if (pago == null)
            return NotFound("No se encontró el pago indicado.");

        if (dto.MontoAbonado <= 0)
            return BadRequest("El monto debe ser mayor a cero.");

        var cliente = await repositorio.ObtenerClienteId(pago.ClienteId);
        if (cliente == null)
            return NotFound("No se encontró el cliente asociado al pago.");

        var diferencia = dto.MontoAbonado - pago.MontoAbonado;
        if (diferencia > cliente.SaldoPendiente)
            return BadRequest("El nuevo monto supera el saldo pendiente del cliente.");

        pago.MontoAbonado = dto.MontoAbonado;
        if (dto.FechaPago > DateTime.MinValue)
            pago.FechaPago = dto.FechaPago;
        if (!string.IsNullOrWhiteSpace(dto.MedioPago))
            pago.MedioPago = dto.MedioPago.Trim();

        await repositorio.Update(pago);

        if (diferencia != 0)
        {
            cliente.SaldoPendiente = Math.Max(0m, cliente.SaldoPendiente - diferencia);
            await clienteRepositorio.Update(cliente);
        }

        return Ok(pago);
    }

    [HttpDelete("{id:int}")]
    public async Task<ActionResult> EliminarPago(int id)
    {
        var pago = (await repositorio.Select()).FirstOrDefault(p => p.Id == id);
        if (pago == null)
            return NotFound("No se encontró el pago indicado.");

        var cliente = await repositorio.ObtenerClienteId(pago.ClienteId);
        var eliminado = await repositorio.Delete(id);
        if (!eliminado)
            return BadRequest("No se pudo eliminar el pago.");

        if (cliente != null && pago.MontoAbonado > 0)
        {
            cliente.SaldoPendiente += pago.MontoAbonado;
            await clienteRepositorio.Update(cliente);
        }

        return Ok(new { mensaje = "Pago eliminado correctamente." });
    }
}
