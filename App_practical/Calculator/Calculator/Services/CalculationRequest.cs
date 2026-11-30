using Calculator.Controllers;

namespace Calculator.Services;

public sealed record CalculationRequest(Guid RequestId, double Num1, double Num2, Operation Operation);

public sealed record CalculationResult(CalculationRequest Request, string Result);
