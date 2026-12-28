import test from "node:test";
import assert from "node:assert/strict";
import { mergeProjectSuggestion } from "./projectSuggestions.js";

const draft = { workOrderNumber: "26031", customerId: "", projectCode: "MANUAL", rfqNumber: "",
  projectTypeId: 1, plannedStartDate: "2027-02-01", references: [], molds: [], isCompleted: false };

test("RFQ fills empty fields without copying its work order or incompatible dates", () => {
  const result = mergeProjectSuggestion(draft, { workOrderNumber: "26001", customerId: "a",
    projectCode: "OLD", rfqNumber: "RFQ-90", projectTypeId: 2, plannedEndDate: "2027-01-15",
    isCompleted: true, actualStartDate: "2026-01-01" }, { allowDefaultType: true });
  assert.equal(result.workOrderNumber, "26031");
  assert.equal(result.projectCode, "MANUAL");
  assert.equal(result.customerId, "a");
  assert.equal(result.rfqNumber, "RFQ-90");
  assert.equal(result.projectTypeId, 2);
  assert.equal(result.plannedEndDate, undefined);
  assert.equal(result.actualStartDate, undefined);
  assert.equal(result.isCompleted, false);
});

test("contract seeds editable references and empty molds without overwriting existing details", () => {
  const source = { customerId: "a", projectTypeId: 2, referenceNumber: "REF", referenceImage: "image", moldCount: 2 };
  const result = mergeProjectSuggestion(draft, source, { referenceKey: "row" });
  assert.deepEqual(result.references, [{ key: "row", referenceNumber: "REF", image: "image" }]);
  assert.deepEqual(result.molds.map((mold) => mold.number), [1, 2]);
  assert.equal(result.projectTypeId, 1);
  const reapplied = mergeProjectSuggestion(result, { ...source, moldCount: 3, referenceNumber: "ref" });
  assert.equal(reapplied.references, result.references);
  assert.equal(reapplied.molds, result.molds);
  assert.equal(mergeProjectSuggestion(result, { customerId: "b" }), result);
});
