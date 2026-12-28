const key = () => globalThis.crypto.randomUUID();
export const inHouseSupplier = "in-house";
export const moldDateFields = [
  ["plannedStartDate", "Planlanan başlangıç"], ["plannedEndDate", "Planlanan bitiş"], ["actualStartDate", "Gerçekleşen başlangıç"],
];
export const nextMoldNumber = (molds) => Math.max(0, ...molds.map((mold) => mold.number)) + 1;
export const nextOperationNumber = (operations) => Math.max(0, ...operations.map((op) => Number(op.number) || 0)) + 10;
export const newOperation = (operations) => ({ key: key(), number: nextOperationNumber(operations), operationTypeId: "" });
export const newSupplier = () => ({ key: key(), selection: "" });
export const newMold = (number) => ({ number, operations: [], suppliers: [] });

export function makeMoldDrafts(molds) {
  return molds.map((mold) => ({
    ...mold,
    operations: mold.operations.map((op) => ({ ...op, key: key() })),
    suppliers: mold.suppliers.map((supplier) => ({
      key: key(), selection: supplier.isInHouse ? inHouseSupplier : supplier.companyId,
      contractTypeId: supplier.contractTypeId ?? undefined,
    })),
  }));
}

export function toMoldPayload(molds) {
  return molds.map((mold) => ({
    number: mold.number,
    ...Object.fromEntries(moldDateFields.map(([name]) => [name, mold[name] || null])),
    operations: mold.operations.map((op) => ({ number: Number(op.number), operationTypeId: Number(op.operationTypeId) })),
    suppliers: mold.suppliers.map(({ selection, contractTypeId }) => ({
      isInHouse: selection === inHouseSupplier, companyId: selection === inHouseSupplier ? null : selection || null,
      ...(contractTypeId !== undefined && { contractTypeId: Number(contractTypeId) }),
    })),
  }));
}
