namespace Farm360.Domain.Exceptions;

/// <summary>
/// The action is allowed, but only after the user has seen a warning and confirmed it (selling an
/// animal inside a medicine's meat withdrawal period, using more medicine than is in stock). The
/// client shows <see cref="Exception.Message"/> and sends the request again with the confirmation
/// flag named by <see cref="Code"/>. Returned as 422 with <c>code</c> in the problem details.
/// </summary>
public sealed class ConfirmationRequiredException : DomainException
{
    /// <summary>The warning: the meat withdrawal period is still running.</summary>
    public const string MeatWithdrawal = "meat-withdrawal";

    /// <summary>The warning: the medicine stock does not cover the doses.</summary>
    public const string StockShort = "stock-short";

    public ConfirmationRequiredException(string code, string message)
        : base(message)
    {
        Code = code;
    }

    public string Code { get; }
}
