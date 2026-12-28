namespace Prilixor.VendorPortal.Application.Onboarding;

/// <summary>Safe stock bounds for vendor inventory writes.</summary>
public static class InventoryQuantityRules
{
    public const int MaxQuantity = 100_000;

    public static bool IsOutOfRange(int quantity) =>
        quantity < 0 || quantity > MaxQuantity;

    public static string RangeMessage =>
        $"Enter a whole number from 0 to {MaxQuantity:N0}.";

    public static string MovementRangeMessage =>
        $"Enter a whole number from 1 to {MaxQuantity:N0}.";
}
