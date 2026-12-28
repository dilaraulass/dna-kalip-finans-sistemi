import { useState } from "react";
import { saveProjectFinanceOverride } from "../../services/projectsApi";
import { useFormChanges } from "../UnsavedChanges/useUnsavedChanges";

export default function ProjectFinanceOverride({ id, kind, version, group, onSaved }) {
  const [form, setForm] = useState(() => ({ amount: group.overrideReason ? String(group.total) : "", reason: "" }));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState("");
  useFormChanges(form, { busy });
  async function save(remove) {
    if (!form.reason.trim() || (!remove && (!form.amount.trim() || !Number.isFinite(Number(form.amount))))) {
      setError("Tutarı ve gerekçeyi doldurun."); return;
    }
    setBusy(true);
    setError("");
    try {
      await saveProjectFinanceOverride(id, kind, { amountTry: remove ? null : Number(form.amount), reason: form.reason, version });
      onSaved();
    } catch (error) { setError(error.message); }
    finally { setBusy(false); }
  }
  return <form className="company-form project-override-form" onSubmit={event => { event.preventDefault(); void save(false); }}>
    <label><span>Manuel tutar (TL)</span><input type="number" min="0" step="0.01" required disabled={busy}
      value={form.amount} onChange={event => setForm(current => ({ ...current, amount: event.target.value }))} /></label>
    <label><span>Gerekçe</span><textarea required maxLength={500} disabled={busy}
      value={form.reason} onChange={event => setForm(current => ({ ...current, reason: event.target.value }))} /></label>
    {error && <small role="alert">{error}</small>}
    <div className="companies-actions">
      <button type="submit" className="companies-primary-btn" disabled={busy}>Manuel tutarı kaydet</button>
      {group.overrideReason && <button type="button" className="companies-secondary-btn" disabled={busy}
        onClick={() => save(true)}>Otomatik tutara dön</button>}
    </div>
  </form>;
}
