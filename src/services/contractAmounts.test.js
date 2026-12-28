import test from "node:test";
import assert from "node:assert/strict";
import {
  formatContractAmount, normalizeContractAmounts, parseContractAmount,
  supplierMoldAmount, supplierPaymentAmounts,
} from "./contractAmounts.js";

test("contract amounts accept Turkish formatting and older decimal values", () => {
  for (const value of ["370.000,50", "370000.50", "370000,50", 370000.5]) {
    assert.equal(parseContractAmount(value), 370000.5);
    assert.equal(formatContractAmount(value), "370.000,50");
  }
  assert.equal(parseContractAmount("370.000"), 370000);
  assert.equal(parseContractAmount("0"), 0);
  assert.equal(parseContractAmount(""), null);
  assert.equal(parseContractAmount("3.70.000"), null);
});

test("supplier rows use cent precision and preserve the split total", () => {
  assert.deepEqual(supplierPaymentAmounts("370.000,50", [60, 40], ["", ""]), [222000.30, 148000.20]);
  assert.deepEqual(supplierPaymentAmounts("370.000,50", [100], [""]), [370000.50]);
  assert.deepEqual(supplierPaymentAmounts("", [100], [""]), [null]);
  assert.deepEqual(supplierPaymentAmounts("100,01", [40, 20, 20, 20], ["", "", "", ""]), [40, 20, 20, 20.01]);
  assert.deepEqual([0, 1, 2].map(i => supplierMoldAmount(100, 3, i)), [33.33, 33.33, 33.34]);
  assert.deepEqual([0, 1, 2, 3].map(i => supplierMoldAmount(.02, 4, i)), [0, 0, 0, .02]);
});

test("contract payload keeps blanks automatic and transmits manual decimals losslessly", () => {
  const form = { totalAmount: "370000.50", supplierOpt2Amount60: "",
    supplierOpt2Amount40: "125000.75", moldAmounts: { first: "0", second: "1500.25" } };
  assert.deepEqual(normalizeContractAmounts(form), {
    totalAmount: "370.000,50", supplierOpt2Amount60: "",
    supplierOpt2Amount40: "125.000,75", moldAmounts: { first: "0,00", second: "1.500,25" },
  });
  assert.equal(form.supplierOpt2Amount40, "125000.75");
});
