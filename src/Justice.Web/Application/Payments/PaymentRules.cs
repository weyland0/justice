using Justice.Web.Application.Common;

namespace Justice.Web.Application.Payments;

internal static class PaymentRules
{
    public static void ValidateAmount(decimal value, string field)
    {
        if (value < 0 || value > 9999999999999999.99m || ((decimal.GetBits(value)[3] >> 16) & 255) > 2)
        {
            throw InputValidation.Error(field, "Введите неотрицательную сумму с точностью до двух знаков.");
        }
    }
}
