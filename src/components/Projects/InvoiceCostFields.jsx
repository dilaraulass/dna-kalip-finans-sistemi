import { useEffect, useState } from "react";
import { getSupplierContractOptions } from "../../services/projectsApi";

export default function InvoiceCostFields({ form, disabled, onChange, validation, contractRef }) {
  const { projectId, companyId, projectCostKind, supplierContractId } = form;
  const [options, setOptions] = useState(null);
  const [error, setError] = useState("");
  const contract = projectCostKind === "contract";
  useEffect(() => {
    if (!contract || !companyId) return;
    const controller = new AbortController();
    getSupplierContractOptions(projectId, companyId, controller.signal).then((data) => {
      if (!controller.signal.aborted) setOptions(data);
    }).catch((err) => { if (!controller.signal.aborted) setError(err.message); });
    return () => controller.abort();
  }, [projectId, companyId, contract]);

  return <div className="document-project-picker">
    <label><span>Proje maliyeti</span>
      <select value={projectCostKind || "unclassified"} disabled={disabled} onChange={(event) => {
        setOptions(null);
        setError("");
        onChange({ projectCostKind: event.target.value, supplierContractId: "" });
      }}>
        <option value="unclassified">Sınıflandırılmamış</option>
        <option value="contract">Sözleşmeye dahil</option>
        <option value="independent">Bağımsız ek gider</option>
      </select>
    </label>
    {contract && <>
      <label><span>Tedarikçi sözleşmesi</span>
        <select required value={supplierContractId || ""} disabled={disabled} ref={contractRef}
          aria-invalid={Boolean(validation?.length)}
          onChange={(event) => onChange({ supplierContractId: event.target.value })}>
          <option value="">{options?.length ? "Sözleşme seçin" : "Uygun sözleşme seçilmedi"}</option>
          {supplierContractId && !options?.some((item) => item.id === supplierContractId) &&
            <option value={supplierContractId}>Mevcut bağlantı</option>}
          {options?.map((item) => <option key={item.id} value={item.id}>{item.contractNumber}</option>)}
        </select>
      </label>
      {validation?.map(message => <small key={message} role="alert">{message}</small>)}
      <small>{error || (!companyId ? "Önce fatura firmasını seçin."
        : !options ? "Sözleşmeler yükleniyor…" : !options.length ? "Bu proje ve firma için aktif tedarikçi sözleşmesi yok."
          : "Bu fatura, sözleşme bedeline ikinci kez eklenmez.")}</small>
    </>}
  </div>;
}
