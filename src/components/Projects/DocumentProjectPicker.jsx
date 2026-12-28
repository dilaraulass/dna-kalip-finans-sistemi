import { useEffect, useId, useState } from "react";
import { getProjects } from "../../services/projectsApi";
import "./DocumentProjectPicker.css";

export default function DocumentProjectPicker({ projectId, workOrderNumber, disabled, onChange }) {
  const id = useId();
  const [search, setSearch] = useState("");
  const [result, setResult] = useState(null);
  const [error, setError] = useState("");
  const [retry, setRetry] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    const { signal } = controller;
    const timer = setTimeout(async () => {
      setResult(null);
      setError("");
      try {
        const data = await getProjects({ page: 0, search: search.trim(), signal });
        if (!signal.aborted) setResult(data);
      } catch (err) {
        if (!signal.aborted) setError(err.message);
      }
    }, 200);
    return () => { clearTimeout(timer); controller.abort(); };
  }, [search, retry]);
  const rows = result?.items ?? [];
  return <div className="document-project-picker">
    <label htmlFor={id}>Proje (isteğe bağlı)</label>
    <input type="search" aria-label="Bağlanacak projeyi ara" placeholder="İş emri, proje kodu veya müşteri ara"
      value={search} maxLength={100} disabled={disabled} onChange={(event) => {
        setResult(null);
        setSearch(event.target.value);
      }} />
    <select id={id} disabled={disabled} value={projectId || ""} onChange={(event) => {
      const value = event.target.value;
      if (!value) onChange("", workOrderNumber);
      else {
        const project = rows.find((row) => row.id === value);
        if (project) onChange(project.id, project.workOrderNumber);
      }
    }}>
      <option value="">Proje seçilmedi</option>
      {projectId && !rows.some((row) => row.id === projectId) && <option value={projectId}>{workOrderNumber || "Bağlı proje"}</option>}
      {rows.map((row) => <option key={row.id} value={row.id}>
        {[row.workOrderNumber, row.projectCode, row.customerName].filter(Boolean).join(" — ")}
      </option>)}
    </select>
    {error ? <div role="alert"><small>Projeler yüklenemedi.</small>{" "}
      <button type="button" disabled={disabled} onClick={() => setRetry((value) => value + 1)}>Tekrar dene</button></div>
      : !result ? <small role="status">Projeler yükleniyor…</small>
        : result.totalCount > rows.length ? <small>İlk {rows.length} proje gösteriliyor. Diğerlerini arayabilirsiniz.</small>
          : rows.length === 0 ? <small>Proje bulunamadı.</small> : null}
  </div>;
}
