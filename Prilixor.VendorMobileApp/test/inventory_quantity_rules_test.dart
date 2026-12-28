import 'package:flutter_test/flutter_test.dart';
import 'package:prilixor_vendor_mobile/core/utils/inventory_quantity_rules.dart';

void main() {
  test('accepts stock from 0 to 100000', () {
    expect(InventoryQuantityRules.isOutOfRange(0), isFalse);
    expect(InventoryQuantityRules.isOutOfRange(100000), isFalse);
  });

  test('rejects stock outside 0 to 100000', () {
    expect(InventoryQuantityRules.isOutOfRange(-1), isTrue);
    expect(InventoryQuantityRules.isOutOfRange(100001), isTrue);
  });
}