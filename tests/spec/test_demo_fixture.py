"""Specification fixture tests (not application tests)."""
from pathlib import Path
from decimal import Decimal
import json
import unittest

SAMPLE = Path(__file__).resolve().parents[2] / 'samples' / 'woodworking_demo.json'

class ManufacturingFixtureTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.case = json.loads(SAMPLE.read_text(encoding='utf-8'))

    def test_bom_expansion_matches_required_stock(self):
        case = self.case
        multiplier = Decimal(str(case['salesOrder']['quantity'])) / Decimal(str(case['bom']['baseQuantity']))
        required = {
            line['itemCode']: Decimal(str(line['quantityPerBase'])) * multiplier
            for line in case['bom']['lines']
        }
        self.assertEqual(required, {k: Decimal(str(v)) for k, v in case['requiredForOrder'].items()})
        self.assertTrue(all(v > 0 for v in required.values()))

    def test_initial_shortages_match(self):
        case = self.case
        shortages = {
            k: max(0, qty - case['initialStock'].get(k, 0))
            for k, qty in case['requiredForOrder'].items()
        }
        shortages = {k: qty for k, qty in shortages.items() if qty > 0}
        self.assertEqual(shortages, case['shortagesBeforePurchase'])

    def test_receipt_then_consumption_matches_end_state(self):
        case = self.case
        stock = case['initialStock'].copy()
        receipt = case['purchaseReceipt']
        stock[receipt['itemCode']] += receipt['quantity']
        for item, qty in case['requiredForOrder'].items():
            self.assertGreaterEqual(stock[item], qty)
            stock[item] -= qty
        stock[case['workOrder']['productCode']] += case['workOrder']['quantity']
        self.assertEqual(stock, case['expectedAfterCompletion'])

    def test_work_order_snapshots_released_bom(self):
        case = self.case
        self.assertEqual(case['bom']['status'], 'Released')
        self.assertEqual(case['workOrder']['bomCode'], case['bom']['code'])

if __name__ == '__main__':
    unittest.main()
