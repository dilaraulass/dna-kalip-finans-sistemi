// Accept Turkish amounts and ungrouped decimal values from older numeric inputs.
// A dot followed by exactly three digits is a Turkish thousands group.
export const contractAmountPattern = "(?:[0-9]+(?:[,.][0-9]{1,2})?|[0-9]{1,3}(?:\\.[0-9]{3})+(?:,[0-9]{1,2})?)";
const amountExpression = new RegExp(`^${contractAmountPattern}$`);
const grouped = /^[0-9]{1,3}(?:\.[0-9]{3})+(?:,[0-9]{1,2})?$/;
const formatter = new Intl.NumberFormat("tr-TR", {
  minimumFractionDigits: 2,
  maximumFractionDigits: 2,
});

export function parseContractAmount(value) {
  if (typeof value === "number") return Number.isFinite(value) && value >= 0 ? value : null;
  const text = String(value ?? "").trim();
  if (!amountExpression.test(text)) return null;
  const amount = Number((grouped.test(text) ? text.replaceAll(".", "") : text).replace(",", "."));
  return Number.isFinite(amount) ? amount : null;
}

export function formatContractAmount(value) {
  const amount = parseContractAmount(value);
  return amount === null ? (value ?? "") : formatter.format(amount);
}

export function supplierPaymentAmounts(total, rates, manualValues) {
  const amount = parseContractAmount(total);
  if (amount === null) return rates.map(() => null);
  const cents = Math.round(amount * 100);
  const fullyAutomatic = manualValues.every(value => parseContractAmount(value) === null);
  let remaining = cents;
  return rates.map((rate, index) => {
    const share = Math.round(cents * rate / 100);
    if (!fullyAutomatic) return share / 100;
    const allocated = index === rates.length - 1 ? remaining : Math.min(remaining, share);
    remaining -= allocated;
    return allocated / 100;
  });
}

export function supplierMoldAmount(total, count, index) {
  if (total === null || count < 2) return null;
  const cents = Math.round(total * 100);
  const share = Math.min(Math.round(cents / count), Math.floor(cents / (count - 1)));
  return (index === count - 1 ? cents - share * (count - 1) : share) / 100;
}

// The legacy milestone reader expects Turkish decimal strings in FormDataJson.
// Leave blank fields blank: the API will derive them from the total and rate.
export function normalizeContractAmounts(form) {
  const normalize = (value) => {
    const amount = parseContractAmount(value);
    return amount === null ? value : formatter.format(amount);
  };
  return {
    ...form,
    ...Object.fromEntries(Object.entries(form)
      .filter(([key]) => key === "totalAmount" || /^supplierOpt[1-5]Amount/.test(key))
      .map(([key, value]) => [key, normalize(value)])),
    ...(form.moldAmounts && { moldAmounts: Object.fromEntries(Object.entries(form.moldAmounts)
      .map(([key, value]) => [key, normalize(value)])) }),
  };
}
