import test from "node:test";
import assert from "node:assert/strict";
import { applySuggestedWorkOrder, getProjects, saveProject, suggestWorkOrder } from "./projectsApi.js";

test("project list encodes search and suggestion is read without a write", async (t) => {
  t.mock.method(globalThis, "fetch", async (url, options) => {
    assert.equal(options.method, "GET");
    if (url.endsWith("/work-order-suggestion")) return Response.json({ workOrderNumber: "26031" });
    assert.equal(url, "/api/projects?page=1&search=RFQ+%26+A");
    return Response.json({ items: [], totalCount: 0, pageSize: 25 });
  });
  assert.deepEqual(await suggestWorkOrder(), { workOrderNumber: "26031" });
  assert.equal((await getProjects({ page: 1, search: "RFQ & A" })).totalCount, 0);
});

test("conflict is not retried automatically; using the new number preserves the draft", async (t) => {
  const draft = { workOrderNumber: "26031", customerId: "customer", projectTypeId: 1, rfqNumber: "RFQ-7",
    plannedEndDate: "2027-01-15", version: "test-version" };
  const writes = [];
  t.mock.method(globalThis, "fetch", async (url, options) => {
    if (url === "/api/auth/csrf") return Response.json({ token: "test-token" });
    assert.equal(url, "/api/projects/project-a");
    assert.equal(options.method, "PUT");
    assert.equal(options.headers.get("X-CSRF-TOKEN"), "test-token");
    writes.push(JSON.parse(options.body));
    return writes.length === 1
      ? Response.json({ code: "work_order_conflict", message: "Numara kullanılıyor", suggestedWorkOrderNumber: "26032" }, { status: 409 })
      : Response.json({ id: "project-a", ...writes[1] });
  });
  let suggestion;
  await assert.rejects(saveProject("project-a", draft), (error) => {
    suggestion = error.suggestedWorkOrderNumber;
    return error.code === "work_order_conflict" && suggestion === "26032";
  });
  assert.equal(writes.length, 1);
  const retry = applySuggestedWorkOrder(draft, suggestion);
  await saveProject("project-a", retry);
  assert.deepEqual(writes, [draft, { ...draft, workOrderNumber: "26032" }]);
  assert.equal(draft.workOrderNumber, "26031");
});
