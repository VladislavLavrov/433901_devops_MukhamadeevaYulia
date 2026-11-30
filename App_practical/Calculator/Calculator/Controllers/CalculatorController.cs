using System.Globalization;
using Calculator.Data;
using Calculator.Services;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using System.Net;

namespace Calculator.Controllers
{
    public enum Operation
    {
        Add,
        Subtract,
        Multiply,
        Divide
    }

    public class CalculatorController : Controller
    {
        private readonly CalculatorContext _context;
        private readonly KafkaProducerService _producer;
        private readonly ILogger<CalculatorController> _logger;

        public CalculatorController(CalculatorContext context, KafkaProducerService producer, ILogger<CalculatorController> logger)
        {
            _context = context;
            _producer = producer;
            _logger = logger;
        }

        [HttpGet]
        public async Task<IActionResult> Index(Guid? requestId, CancellationToken cancellationToken)
        {
            if (requestId is null)
                return View();

            DataInputVariant? calculation = null;
            for (var attempt = 0; attempt < 16 && calculation is null; attempt++)
            {
                if (attempt > 0)
                    await Task.Delay(250, cancellationToken);

                calculation = await _context.DataInputVariants.AsNoTracking()
                    .SingleOrDefaultAsync(value => value.RequestId == requestId, cancellationToken);
            }

            if (calculation is null)
            {
                ViewBag.PendingRequest = requestId;
                return View();
            }

            ViewBag.Num1 = calculation.Operand_1;
            ViewBag.Num2 = calculation.Operand_2;
            ViewBag.Operation = calculation.Type_operation;
            ViewBag.Result = calculation.Result;
            ViewBag.KafkaStatus = "Консьюмер Kafka обработал запрос и сохранил результат в MariaDB.";
            return View();
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> Calculate(double num1, double num2, Operation operation, CancellationToken cancellationToken)
        {
            ViewBag.Num1 = num1.ToString(CultureInfo.InvariantCulture);
            ViewBag.Num2 = num2.ToString(CultureInfo.InvariantCulture);
            ViewBag.Operation = operation.ToString();

            if (!ModelState.IsValid || !double.IsFinite(num1) || !double.IsFinite(num2) || !Enum.IsDefined(operation))
            {
                ViewBag.Error = "Проверьте числа и выбранную операцию.";
                return View("Index");
            }

            if (operation == Operation.Divide && num2 == 0)
            {
                ViewBag.Error = "На ноль делить нельзя.";
                return View("Index");
            }

            var request = new CalculationRequest(Guid.NewGuid(), num1, num2, operation);
            try
            {
                await _producer.ProduceAsync(request, cancellationToken);
                return RedirectToAction(nameof(Index), new { requestId = request.RequestId });
            }
            catch (Confluent.Kafka.KafkaException ex)
            {
                _logger.LogError(ex, "Не удалось отправить запрос {Id} в Kafka", request.RequestId);
                ViewBag.Error = "Не удалось подтвердить отправку запроса в Kafka.";
                return View("Index");
            }
        }

        [HttpPost]
        public async Task<IActionResult> Callback([FromBody] CalculationResult? response, CancellationToken cancellationToken)
        {
            if (HttpContext.Connection.RemoteIpAddress is not { } address ||
                !IPAddress.IsLoopback(address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address))
                return NotFound();

            if (!ModelState.IsValid || response?.Request is not { } request || request.RequestId == Guid.Empty)
                return BadRequest();

            var calculation = new DataInputVariant
            {
                RequestId = request.RequestId,
                Operand_1 = request.Num1.ToString(CultureInfo.InvariantCulture),
                Operand_2 = request.Num2.ToString(CultureInfo.InvariantCulture),
                Type_operation = request.Operation.ToString(),
                Result = response.Result
            };

            if (await _context.DataInputVariants.AnyAsync(value => value.RequestId == request.RequestId, cancellationToken))
                return Ok();

            _context.DataInputVariants.Add(calculation);
            try
            {
                await _context.SaveChangesAsync(cancellationToken);
            }
            catch (DbUpdateException)
            {
                if (!await _context.DataInputVariants.AnyAsync(value => value.RequestId == request.RequestId, cancellationToken))
                    throw;
            }

            return Ok();
        }
    }
}
