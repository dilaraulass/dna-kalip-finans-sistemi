import test from "node:test";
import assert from "node:assert/strict";
import { makeMoldDrafts, nextOperationNumber, toMoldPayload } from "./projectMolds.js";
import { applySuggestedWorkOrder } from "./projectsApi.js";

test("mold drafts keep operation numbering and supplier assignments independent", () => {
  const original = [
    { number: 1, plannedStartDate: "2027-01-05", plannedEndDate: null, actualStartDate: null,
      operations: [{ number: 30, operationTypeId: 2 }], suppliers: [{ isInHouse: true, companyId: null }] },
    { number: 2, plannedStartDate: null, plannedEndDate: null, actualStartDate: null,
      operations: [{ number: 10, operationTypeId: 4 }], suppliers: [{ isInHouse: false, companyId: "supplier-a" }] },
  ];
  const molds = makeMoldDrafts(original);
  assert.equal(nextOperationNumber(molds[0].operations), 40);
  assert.equal(nextOperationNumber(molds[1].operations), 20);
  assert.equal(nextOperationNumber([]), 10);
  const corrected = applySuggestedWorkOrder({ workOrderNumber: "26031", molds }, "26032");
  assert.deepEqual(toMoldPayload(corrected.molds), original);
});
