import { newMold } from "./projectMolds.js";

export function mergeProjectSuggestion(form, source, { allowDefaultType = false, referenceKey } = {}) {
  const blank = (value) => value == null || (typeof value === "string" && !value.trim());
  // An asynchronously loaded suggestion must not cross the customer selected in the meantime.
  if (form.customerId && source.customerId && form.customerId !== source.customerId) return form;
  const next = { ...form };
  for (const field of ["customerId", "endCustomerId", "projectCode", "rfqNumber", "projectTypeId"]) {
    if ((blank(form[field]) || (field === "projectTypeId" && allowDefaultType)) && !blank(source[field]))
      next[field] = source[field];
  }
  const dates = ["plannedStartDate", "plannedFirstSampleDate", "plannedEndDate"];
  const proposed = dates.map((field) => form[field] || source[field] || "");
  const populated = proposed.filter(Boolean);
  if (populated.every((value, index) => index === 0 || populated[index - 1] <= value))
    dates.forEach((field, index) => { next[field] = proposed[index]; });

  const reference = source.referenceNumber;
  if (reference && form.references.length < 6 &&
    !form.references.some((row) => row.referenceNumber.trim().toUpperCase() === reference.toUpperCase())) {
    next.references = [...form.references, { key: referenceKey, referenceNumber: reference, image: source.referenceImage || null }];
  }
  if (!form.molds.length && Number.isInteger(source.moldCount) && source.moldCount > 0 && source.moldCount <= 50)
    next.molds = Array.from({ length: source.moldCount }, (_, index) => newMold(index + 1));
  return next;
}
