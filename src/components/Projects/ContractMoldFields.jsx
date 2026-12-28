import { useEffect, useState } from "react";
import { getContractMoldOptions } from "../../services/projectsApi";
import "./DocumentProjectPicker.css";

export default function ContractMoldFields({ projectId, companyId, selected, disabled, onChange }) {
  const [result, setResult] = useState(null);
  const [attempt, setAttempt] = useState(0);
  useEffect(() => {
    if (!companyId) return;
    const controller = new AbortController();
    getContractMoldOptions(projectId, companyId, controller.signal).then((rows) => {
      if (!controller.signal.aborted) setResult({ rows });
    }).catch((err) => {
      if (!controller.signal.aborted) setResult({ error: err.message });
    });
    return () => controller.abort();
  }, [projectId, companyId, attempt]);

  return <fieldset className="document-project-picker contract-mold-fields" disabled={disabled}>
    <legend>Sözleşmenin kapsadığı kalıplar (isteğe bağlı)</legend>
    {!companyId ? <small>Önce sözleşmenin tedarikçisini seçin.</small>
      : !result ? <small role="status">Kalıp atamaları yükleniyor…</small>
        : result.error ? <small role="alert">{result.error}{" "}
          <button type="button" onClick={() => { setResult(null); setAttempt((value) => value + 1); }}>Tekrar dene</button>
        </small>
          : result.rows.length === 0 ? <small>Projede bu firmaya atanmış kalıp yok. Önce Proje Takip ekranından atama yapın.</small>
            : <div className="contract-mold-options">{result.rows.map((row) => <label key={row.id}>
              <input type="checkbox" checked={selected.includes(row.id)} onChange={(event) => onChange(event.target.checked
                ? [...selected, row.id] : selected.filter((id) => id !== row.id))} />
              Kalıp {row.moldNumber}
            </label>)}</div>}
  </fieldset>;
}
