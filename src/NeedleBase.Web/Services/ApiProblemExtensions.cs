using Microsoft.AspNetCore.Mvc.ModelBinding;
using NeedleBase.Application.Contracts.Errors;

namespace NeedleBase.Web.Services;

/// <summary>ProblemDetails → form field errors (web-plan WC1): the shared way write forms surface Api validation.</summary>
public static class ApiProblemExtensions
{
    /// <summary>
    /// The first message the Api tied to one form field, or null. Matching is by field name, case-insensitive
    /// ("Amount" finds "amount" and the last segment of "Lines[0].Amount"-style keys).
    /// </summary>
    public static string? FieldError(this ApiProblem problem, string field)
    {
        if (string.IsNullOrWhiteSpace(field) || problem.Errors.Count == 0)
        {
            return null;
        }

        foreach (var (key, messages) in problem.Errors)
        {
            if (KeyMatches(key, field))
            {
                var message = messages.FirstOrDefault(m => !string.IsNullOrWhiteSpace(m));
                if (message is not null)
                {
                    return message;
                }
            }
        }

        return null;
    }

    /// <summary>
    /// Copies every Api field error into <see cref="ModelStateDictionary"/> under its field name, so
    /// <c>asp-validation-for</c> shows it beside the field. Body-level errors (empty key) become page-level ("").
    /// </summary>
    public static void AddToModelState(this ApiProblem problem, ModelStateDictionary modelState)
    {
        foreach (var (key, messages) in problem.Errors)
        {
            foreach (var message in messages)
            {
                if (!string.IsNullOrWhiteSpace(message))
                {
                    modelState.AddModelError(key, message);
                }
            }
        }
    }

    private static bool KeyMatches(string key, string field)
    {
        if (string.Equals(key, field, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        // "Lines[0].Amount" / "request.Amount" → last segment "Amount".
        var last = key.Split('.', '[')[^1].TrimEnd(']');
        return string.Equals(last, field, StringComparison.OrdinalIgnoreCase);
    }
}
