import { csrfFetch } from "./csrfFetch.js";

async function request(path, { signal, method = "GET", body } = {}) {
  const response = await csrfFetch(`/api/projects${path}`, {
    method, signal,
    headers: { Accept: "application/json", ...(body && { "Content-Type": "application/json" }) },
    body: body ? JSON.stringify(body) : undefined,
  });
  const data = await response.json().catch(() => null);
  if (!response.ok) {
    const error = new Error(data?.message || Object.values(data?.errors ?? {}).flat().join(" ") ||
      data?.title || `Proje isteği başarısız oldu (${response.status}).`);
    error.code = data?.code;
    error.suggestedWorkOrderNumber = data?.suggestedWorkOrderNumber;
    throw error;
  }
  return data;
}

export function getProjects({ page, search, signal, includeFinance }) {
  return request(`?${new URLSearchParams({ page, search, ...(includeFinance && { includeFinance: "true" }) })}`, { signal });
}

export const getProject = (id, signal) => request(`/${encodeURIComponent(id)}`, { signal });
export const getProjectContracts = (id, signal) => request(`/${encodeURIComponent(id)}/contracts`, { signal });
export const getContractMoldOptions = (id, companyId, signal) =>
  request(`/${encodeURIComponent(id)}/contract-mold-options?${new URLSearchParams({ companyId })}`, { signal });
export function getProjectSuggestions(mode, search, { customerId, excludeId, signal } = {}) {
  const query = new URLSearchParams({ search });
  if (customerId) query.set("customerId", customerId);
  if (excludeId && mode === "rfq") query.set("excludeId", excludeId);
  return request(`/suggestions/${mode === "rfq" ? "rfq" : "customer-contracts"}?${query}`, { signal });
}
export const getCustomerContractSuggestion = (id, signal) =>
  request(`/suggestions/customer-contracts/${encodeURIComponent(id)}`, { signal });
export const getProjectFinance = (id, signal) => request(`/${encodeURIComponent(id)}/finance-summary`, { signal });
export const saveProjectFinanceOverride = (id, kind, body) =>
  request(`/${encodeURIComponent(id)}/finance-override/${encodeURIComponent(kind)}`, { method: "PUT", body });
export const getSupplierContractOptions = (id, companyId, signal) =>
  request(`/${encodeURIComponent(id)}/supplier-contract-options?${new URLSearchParams({ companyId })}`, { signal });
export const getProjectTypes = (signal) => request("/types", { signal });
export const createProjectType = (name) => request("/types", { method: "POST", body: { name } });
export const saveProjectDates = (id, body) => request(`/${encodeURIComponent(id)}/dates`, { method: "PATCH", body });
export const getProjectStartDateSuggestion = (id, signal) => request(`/${encodeURIComponent(id)}/start-date-suggestion`, { signal });
export const getOperationTypes = (signal) => request("/operation-types", { signal });
export const suggestWorkOrder = (signal) => request("/work-order-suggestion", { signal });
export const saveProject = (id, body) => request(id ? `/${encodeURIComponent(id)}` : "", {
  method: id ? "PUT" : "POST", body,
});

export function applySuggestedWorkOrder(form, number) {
  return { ...form, workOrderNumber: number };
}
