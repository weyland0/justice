using Justice.Web.Application.Common;

namespace Justice.Web.Application.Statistics;

internal static class PeriodRules
{
    public static void Validate(DateOnly from, DateOnly to)
    {
        if (from == default || to <= from)
        {
            throw InputValidation.Error("to", "Дата окончания должна следовать за датой начала.");
        }
    }
}
