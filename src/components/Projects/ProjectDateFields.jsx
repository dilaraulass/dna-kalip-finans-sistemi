import { useState } from "react";
import { getProjectStartDateSuggestion, saveProjectDates } from "../../services/projectsApi";
import { useFormChanges } from "../UnsavedChanges/useUnsavedChanges";
import { useAuth } from "../../auth/useAuth";

const groups = [
  ["Planlanan", ["plannedStartDate", "plannedFirstSampleDate", "plannedEndDate"]],
  ["Gerçekleşen", ["actualStartDate", "actualFirstSampleDate", "actualEndDate"]],
];
const labels = ["Başlangıç", "İlk numune", "Bitiş"];

export default function ProjectDateFields({ row, onSaved }) {
  const { can } = useAuth();
  const [form, setForm] = useState(() => Object.fromEntries(groups.flatMap(([, keys]) => keys.map(key => [key, row[key] || ""]))));
  const [busy, setBusy] = useState(false);
  const [message, setMessage] = useState("");
  useFormChanges(form, { busy });

  async function save(event) {
    event.preventDefault();
    setBusy(true);
    setMessage("");
    try {
      await saveProjectDates(row.id, { ...Object.fromEntries(Object.entries(form).map(([key, value]) => [key, value || null])), version: row.version });
      onSaved();
    } catch (error) { setMessage(error.message); }
    finally { setBusy(false); }
  }

  async function suggest() {
    setBusy(true);
    setMessage("");
    try {
      const source = await getProjectStartDateSuggestion(row.id);
      setForm(current => ({ ...current, actualStartDate: source.date }));
      setMessage(`${source.contractNumber} sözleşmesinin tarihi önerildi. Kaydetmeden önce kontrol edin.`);
    } catch (error) { setMessage(error.message); }
    finally { setBusy(false); }
  }

  return <form className="company-form project-form" onSubmit={save}>
    {groups.map(([title, keys]) => <fieldset disabled={busy} key={title}>
      <legend>{title} tarihler</legend>
      <div className="project-fields project-dates">{keys.map((key, index) => <label key={key}>
        <span>{labels[index]}</span><input type="date" value={form[key]}
          onChange={event => setForm(current => ({ ...current, [key]: event.target.value }))} />
      </label>)}</div>
    </fieldset>)}
    {can("contracts.view") && !form.actualStartDate && <button type="button" className="companies-secondary-btn"
      disabled={busy} onClick={suggest}>Başlangıç için sözleşme tarihini öner</button>}
    {message && <small role="status">{message}</small>}
    <button type="submit" className="companies-primary-btn" disabled={busy}>Tarihleri kaydet</button>
  </form>;
}
