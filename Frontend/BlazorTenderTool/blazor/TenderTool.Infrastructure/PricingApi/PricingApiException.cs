#nullable enable

namespace TenderTool.Infrastructure.PricingApi;

public sealed class PricingApiException : Exception
{
    public PricingApiException(string code, string message, int statusCode)
        : base(message)
    {
        Code = code;
        StatusCode = statusCode;
    }

    public string Code { get; }

    public int StatusCode { get; }
}
