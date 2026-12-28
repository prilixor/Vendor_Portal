/// Safe stock bounds matching the live vendor inventory API.
class InventoryQuantityRules {
  InventoryQuantityRules._();

  static const int maxQuantity = 100000;
  static const String rangeMessage = 'Enter a whole number from 0 to 100,000.';
  static const String movementRangeMessage =
      'Enter a whole number from 1 to 100,000.';

  static bool isOutOfRange(int quantity) =>
      quantity < 0 || quantity > maxQuantity;
}