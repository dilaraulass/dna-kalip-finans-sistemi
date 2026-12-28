import { useEffect, useRef, useState } from "react";
import { getCustomerContractSuggestion, getProjectSuggestions } from "../../services/projectsApi";

export default function ProjectSuggestionFields({ id, customerId, rfqNumber, canViewContracts, disabled, onApply }) {
  const [mode, setMode] = useState("rfq");
  const [search, setSearch] = useState("");
  const [rows, setRows] = useState(null);
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState("");
  const request = useRef(null);
  const term = (search || (mode === "rfq" ? rfqNumber : "")).trim();
  useEffect(() => () => request.current?.abort(), []);

  function reset() {
    request.current?.abort();
    setRows(null);
    setBusy(false);
    setMessage("");
  }

  async function run(action) {
    request.current?.abort();
    const controller = new AbortController();
    request.current = controller;
    setBusy(true);
    setMessage("");
    try { await action(controller.signal); }
    catch (error) { if (!controller.signal.aborted) setMessage(error.message); }
    finally { if (!controller.signal.aborted) setBusy(false); }
  }

  return <fieldset disabled={disabled} className="project-suggestions">
    <legend>Önerilerden doldur</legend>
    <small>Yalnızca boş bilgiler doldurulur, iş emri numarası korunur. Formdaki önerileri değiştirebilirsiniz.</small>
    <div className="project-fields">
      <label><span>Kaynak</span><select value={mode} onChange={(event) => {
        reset(); setMode(event.target.value); setSearch("");
      }}>
        <option value="rfq">Geçmiş RFQ kaydı</option>
        {canViewContracts && <option value="contract">Müşteri sözleşmesi</option>}
      </select></label>
      <label><span>{mode === "rfq" ? "RFQ numarası" : "Sözleşme no, proje kodu veya müşteri"}</span>
        <input type="search" maxLength={100} value={search} placeholder={mode === "rfq" ? rfqNumber || "RFQ numarası girin" : "Sözleşme arayın"}
          onChange={(event) => { reset(); setSearch(event.target.value); }}
          onKeyDown={(event) => { if (event.key === "Enter") event.preventDefault(); }} />
      </label>
    </div>
    <button type="button" className="companies-secondary-btn" disabled={!term || busy} onClick={() => {
      setRows(null);
      void run(async (signal) => {
        const data = await getProjectSuggestions(mode, term, { customerId, excludeId: id, signal });
        if (!signal.aborted) setRows(data);
      });
    }}>Önerileri ara</button>
    {busy && <small role="status">Öneriler yükleniyor…</small>}
    {rows?.length === 0 && <small>Uygun kayıt bulunamadı.</small>}
    {rows?.length > 0 && <ul>{rows.map((row) => <li key={row.id}>
      <span>{[row.label, row.companyName, row.workOrderNumber].filter(Boolean).join(" — ")}</span>
      <button type="button" className="companies-secondary-btn" disabled={busy} onClick={() => void run(async (signal) => {
        const source = mode === "rfq" ? row : await getCustomerContractSuggestion(row.id, signal);
        if (signal.aborted) return;
        onApply(source);
        setMessage("Öneri forma uygulandı. Dolu alanlar korundu; kaydetmeden önce kontrol edin.");
      })}>Bu kaydı kullan</button>
    </li>)}</ul>}
    {message && <small role="status">{message}</small>}
  </fieldset>;
}
