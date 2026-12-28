namespace GrainRoute.Application.Common;

/// <summary>Base type for expected business errors. The API turns these into ProblemDetails responses.</summary>
public abstract class AppException(string message) : Exception(message)
{
    public abstract int StatusCode { get; }
}

public sealed class NotFoundException(string entity, object id)
    : AppException($"{entity} '{id}' was not found.")
{
    public override int StatusCode => 404;
}

public sealed class BusinessRuleException(string message) : AppException(message)
{
    public override int StatusCode => 409;
}

public sealed class RequestValidationException(IDictionary<string, string[]> errors)
    : AppException("One or more validation errors occurred.")
{
    public IDictionary<string, string[]> Errors { get; } = errors;
    public override int StatusCode => 400;

    public static RequestValidationException Single(string field, string message) =>
        new(new Dictionary<string, string[]> { [field] = new[] { message } });
}
