import { useEffect, useRef, useState } from "react";
import Drawer from "../components/Drawer/Drawer";
import { useFormChanges } from "../components/UnsavedChanges/useUnsavedChanges";
import { useAuth } from "../auth/useAuth";
import { getCompanies } from "../services/companiesApi";
import {
  applySuggestedWorkOrder, createProjectType, getOperationTypes, getProject, getProjects, getProjectTypes, saveProject, suggestWorkOrder,
} from "../services/projectsApi";
import ProjectDateFields from "../components/Projects/ProjectDateFields";
import ProjectMoldsFields from "../components/Projects/ProjectMoldsFields";
import ProjectContracts from "../components/Projects/ProjectContracts";
import ProjectSuggestionFields from "../components/Projects/ProjectSuggestionFields";
import { mergeProjectSuggestion } from "../services/projectSuggestions";
import ProjectReferenceField from "../components/Projects/ProjectReferenceField";
import ProjectFinanceDetail from "../components/Projects/ProjectFinanceDetail";
import { Link } from "react-router-dom";
import { makeMoldDrafts, toMoldPayload } from "../services/projectMolds";
import "./Companies.css";
import "./Projects.css";

const textFields = [
  ["workOrderNumber", "İş emri numarası", 50],
  ["projectCode", "Proje kodu", 50],
  ["rfqNumber", "RFQ numarası", 100],
];
const dates = [
  ["Planlanan tarihler", [["plannedStartDate", "Başlangıç"], ["plannedFirstSampleDate", "İlk numune"], ["plannedEndDate", "Bitiş"]]],
  ["Gerçekleşen tarihler", [["actualStartDate", "Başlangıç"], ["actualFirstSampleDate", "İlk numune"], ["actualEndDate", "Bitiş"]]],
];
const formatDate = (value) => value ? value.split("-").reverse().join(".") : "—";
const financialColumns = [["customer", "Müşteri sözleşmeleri"], ["supplier", "Tedarikçi sözleşmeleri"],
  ["expenses", "Faturalar"], ["profit", "Öngörülen kâr"]];

export default function Projects({ finance = false }) {
  const { can } = useAuth();
  const editable = !finance && can("projects.edit");
  const [search, setSearch] = useState("");
  const [page, setPage] = useState(0);
  const [revision, setRevision] = useState(0);
  const [result, setResult] = useState(null);
  const [error, setError] = useState("");
  const [editor, setEditor] = useState(null);
  const [notice, setNotice] = useState("");

  useEffect(() => {
    const controller = new AbortController();
    const timer = setTimeout(async () => {
      setResult(null);
      setError("");
      try {
        const data = await getProjects({ page, search: search.trim(), signal: controller.signal, includeFinance: finance });
        if (!controller.signal.aborted) setResult(data);
      } catch (err) {
        if (!controller.signal.aborted) setError(err.message);
      }
    }, 200);
    return () => { clearTimeout(timer); controller.abort(); };
  }, [page, search, revision, finance]);

  function onSaved(project) {
    setEditor(null);
    setNotice(`${project.workOrderNumber} numaralı proje kaydedildi.`);
    setSearch("");
    setPage(0);
    setRevision((value) => value + 1);
  }

  return (
    <section className="companies-page">
      <div className="companies-panel">
        <div className="companies-header">
          <div>
            <h1>{finance ? "Proje Finans Takip" : "Proje Takip"}</h1>
            <p>{finance ? "Sözleşme ve fatura toplamlarını görmek için bir iş emri seçin."
              : "İş emirlerini, müşterileri ve proje tarihlerini takip edin."}</p>
          </div>
          <div className="companies-actions">
            {can("finance.view") && <Link className="project-link" to={finance ? "/projects" : "/projects/finance"}>
              {finance ? "Proje Takip" : "Proje Finans Takip"}
            </Link>}
            <input className="companies-search" type="search" aria-label="Proje ara" placeholder="İş emri, müşteri, proje kodu veya RFQ"
              maxLength={100} value={search} onChange={(event) => { setSearch(event.target.value); setPage(0); }} />
            {editable && <button type="button" className="companies-primary-btn" onClick={() => setEditor({ id: null })}>Yeni proje</button>}
          </div>
        </div>
        {notice && <p className="companies-status" role="status">{notice}</p>}
        {error ? <div className="companies-status error" role="alert">{error}{" "}
          <button type="button" className="companies-secondary-btn" onClick={() => setRevision((value) => value + 1)}>Tekrar dene</button>
        </div> : !result ? <p className="companies-status" role="status">Projeler yükleniyor…</p>
          : !result.items.length ? <p className="companies-empty">{search.trim() ? "Aramanızla eşleşen proje yok." : "Henüz proje yok."}</p>
          : <div className="projects-table-wrap">
            <table className="projects-table">
              <thead><tr>{["İş emri", "Müşteri", "Proje kodu", "RFQ", "Proje türü", "Planlanan bitiş", "Durum",
                ...(finance ? financialColumns.map(([, label]) => label) : [])].map((label) =>
                <th key={label} scope="col">{label}</th>)}</tr></thead>
              <tbody>{result.items.map((row) =>
                <tr key={row.id} className={row.completedOn ? "project-completed-row" : undefined}>
                  <td><button type="button" className="project-link" onClick={() => setEditor({ id: row.id })}>{row.workOrderNumber}</button></td>
                  <td>{row.customerName}</td><td>{row.projectCode || "—"}</td><td>{row.rfqNumber || "—"}</td>
                  <td>{row.projectTypeName}</td><td>{editable
                    ? <button type="button" className="project-link" aria-label={`${row.workOrderNumber} tarihlerini düzenle`}
                      onClick={() => setEditor({ id: row.id, dateRow: row })}>{formatDate(row.plannedEndDate)} · Düzenle</button>
                    : formatDate(row.plannedEndDate)}</td>
                  <td><span className={row.completedOn ? "project-state completed" : "project-state"}>{row.completedOn ? "Tamamlandı" : "Açık"}</span>
                    {row.completedOn && <small className="project-completed-date">{formatDate(row.completedOn)}</small>}</td>
                  {finance && financialColumns.map(([key, label]) => {
                    const info = result.finance?.[row.id];
                    const amount = info?.[key];
                    return <td key={key}><button type="button" className="project-link"
                      aria-label={`${row.workOrderNumber} ${label} detayı`}
                      onClick={() => setEditor({ id: row.id, financeGroup: key })}>
                      {amount == null ? "Hesaplanamadı" : `${amount.toLocaleString("tr-TR", { minimumFractionDigits: 2 })} TL`}
                    </button>{key === "profit" && info?.hasManual && <small className="project-manual-tag">Manuel tutar var</small>}</td>;
                  })}
                </tr>)}</tbody>
            </table>
          </div>}
        {result && (page > 0 || result.totalCount > result.pageSize) && <div className="projects-pagination">
          <button type="button" className="companies-secondary-btn" disabled={page === 0} onClick={() => setPage(page - 1)}>Önceki</button>
          <span>Sayfa {page + 1} / {Math.max(1, Math.ceil(result.totalCount / result.pageSize))}</span>
          <button type="button" className="companies-secondary-btn" disabled={(page + 1) * result.pageSize >= result.totalCount}
            onClick={() => setPage(page + 1)}>Sonraki</button>
        </div>}
      </div>
      {editor && <Drawer isOpen title={finance ? "Proje finans özeti" : editor.dateRow ? "Proje tarihleri" : editor.id ? (editable ? "Projeyi düzenle" : "Proje bilgileri") : "Yeni proje"}
        width={finance ? "min(880px, 100vw)" : "min(640px, 100vw)"} onClose={() => setEditor(null)}>
        {finance ? <ProjectFinanceDetail id={editor.id} initialGroup={editor.financeGroup}
          onUpdated={() => setRevision(value => value + 1)} /> : editor.dateRow
          ? <ProjectDateFields row={editor.dateRow} onSaved={() => {
            setNotice("Proje tarihleri kaydedildi."); setEditor(null); setRevision(value => value + 1);
          }} />
          : <ProjectEditor id={editor.id} editable={editable} onSaved={onSaved} />}
      </Drawer>}
    </section>
  );
}

function ProjectEditor({ id, editable, onSaved }) {
  const [data, setData] = useState(null);
  const [error, setError] = useState("");
  const [attempt, setAttempt] = useState(0);
  useEffect(() => {
    const controller = new AbortController();
    const { signal } = controller;
    const source = id ? getProject(id, signal) : suggestWorkOrder(signal).then((suggestion) => ({
      ...suggestion, suggestionUnavailable: !suggestion.workOrderNumber,
    })).catch((err) => {
      if (signal.aborted) throw err;
      return { workOrderNumber: "", suggestionUnavailable: true };
    });
    Promise.all([source, getCompanies({ signal }), getProjectTypes(signal), getOperationTypes(signal)]).then(([project, companies, types, operationTypes]) => {
      if (!signal.aborted) setData({ project, companies, types, operationTypes });
    }).catch((err) => { if (!signal.aborted) setError(err.message); });
    return () => controller.abort();
  }, [id, attempt]);
  if (error) return <div className="companies-status error" role="alert">{error}{" "}
    <button type="button" className="companies-secondary-btn" onClick={() => { setError(""); setAttempt((value) => value + 1); }}>Tekrar dene</button>
  </div>;
  if (!data) return <p className="companies-status" role="status">Proje bilgileri hazırlanıyor…</p>;
  return <ProjectForm id={id} editable={editable} onSaved={onSaved} {...data} />;
}

function ProjectForm({ project, companies, types, operationTypes, id, editable, onSaved }) {
  const { can } = useAuth();
  const [typeOptions, setTypeOptions] = useState(types);
  const [typeName, setTypeName] = useState(null);
  const [typeBusy, setTypeBusy] = useState(false);
  const [typeError, setTypeError] = useState("");
  const [form, setForm] = useState(() => ({
    customerId: project.customerId || "",
    endCustomerId: project.endCustomerId || "",
    projectTypeId: project.projectTypeId ?? types.find((type) => type.name === "OFF-TOOL")?.id ?? "",
    molds: makeMoldDrafts(project.molds ?? []),
    references: (project.references ?? []).map((reference) => ({ ...reference, key: crypto.randomUUID() })),
    isCompleted: Boolean(project.completedOn),
    completedOn: project.completedOn || "",
    ...Object.fromEntries([...textFields, ...dates.flatMap(([, fields]) => fields)].map(([key]) => [key, project[key] || ""])),
  }));
  const [error, setError] = useState(null);
  const [saving, setSaving] = useState(false);
  const [readingCount, setReadingCount] = useState(0);
  const busy = useRef(false);
  const numberInput = useRef(null);
  const typeChosen = useRef(Boolean(id));
  useFormChanges(form, { enabled: editable, busy: saving || typeBusy || readingCount > 0 });

  async function addType() {
    setTypeBusy(true);
    setTypeError("");
    try {
      const type = await createProjectType(typeName.trim());
      setTypeOptions(current => [...current, type].sort((a, b) => a.name.localeCompare(b.name, "tr")));
      typeChosen.current = true;
      setForm(current => ({ ...current, projectTypeId: type.id }));
      setTypeName(null);
    } catch (error) { setTypeError(error.message); }
    finally { setTypeBusy(false); }
  }

  function change(event) {
    const { name, value } = event.target;
    if (name === "projectTypeId") typeChosen.current = true;
    setForm((current) => ({ ...current, [name]: value }));
    if (name === "workOrderNumber" && error?.code === "work_order_conflict") setError(null);
  }

  async function submit(event) {
    event.preventDefault();
    if (!editable || busy.current || typeBusy || readingCount > 0) return;
    busy.current = true;
    setSaving(true);
    setError(null);
    try {
      const body = Object.fromEntries(Object.entries(form).map(([key, value]) => [key, value === "" ? null : value]));
      const saved = await saveProject(id, { ...body, molds: toMoldPayload(form.molds),
        completedOn: form.isCompleted ? form.completedOn || null : null,
        references: form.references.map(({ referenceNumber, image }) => ({ referenceNumber: referenceNumber.trim(), image })),
        projectTypeId: Number(form.projectTypeId), version: project.version });
      onSaved(saved);
    } catch (err) {
      setError(err);
    } finally {
      busy.current = false;
      setSaving(false);
    }
  }

  const conflict = error?.code === "work_order_conflict";
  return (
    <form className="company-form project-form" onSubmit={submit}>
      {error && <div className="companies-status error" role="alert" id="project-save-error">
        {error.message}
        {conflict && error.suggestedWorkOrderNumber && <div>
          <button type="button" className="companies-secondary-btn" onClick={() => {
            setForm((current) => applySuggestedWorkOrder(current, error.suggestedWorkOrderNumber));
            setError(null);
            numberInput.current?.focus();
          }}>{error.suggestedWorkOrderNumber} numarasını kullan</button>
        </div>}
      </div>}
      {editable && <ProjectSuggestionFields key={form.customerId} id={id} customerId={form.customerId}
        rfqNumber={form.rfqNumber} canViewContracts={can("contracts.view")} disabled={saving || readingCount > 0}
        onApply={(source) => {
          const allowDefaultType = !typeChosen.current;
          if (source.projectTypeId) typeChosen.current = true;
          const referenceKey = crypto.randomUUID();
          setForm((current) => mergeProjectSuggestion(current, source, { allowDefaultType, referenceKey }));
        }} />}
      <fieldset disabled={saving || !editable}>
        <legend>Genel bilgiler</legend>
        <div className="project-fields">
          {textFields.map(([name, label, maxLength]) => <label key={name}>
            <span>{label}</span>
            <input name={name} maxLength={maxLength} value={form[name]} onChange={change}
              ref={name === "workOrderNumber" ? numberInput : undefined}
              required={name === "workOrderNumber" && Boolean(id)}
              aria-invalid={name === "workOrderNumber" && conflict}
              aria-describedby={name === "workOrderNumber" ? (conflict ? "project-save-error" : "project-number-help") : undefined} />
            {name === "workOrderNumber" && <small className="project-help" id="project-number-help">{id ? "Gerekirse değiştirebilirsiniz."
              : project.suggestionUnavailable ? "Öneri alınamadı. Boş bırakırsanız kayıtta tekrar denenir."
                : "Boş bırakırsanız otomatik atanır."}</small>}
          </label>)}
          <div className="project-type-field">
            <div className="project-field-heading">
              <label htmlFor="project-type-select">Proje türü</label>
              {editable && typeName === null && <button type="button" className="project-link"
                onClick={() => setTypeName("")}>Yeni tür ekle</button>}
            </div>
            <select id="project-type-select" name="projectTypeId" value={form.projectTypeId} onChange={change} required>
              <option value="">Tür seçin</option>{typeOptions.map((type) => <option key={type.id} value={type.id}>{type.name}</option>)}
            </select>
          </div>
          {editable && (typeName !== null || typeError) && <div className="project-type-editor">
            {typeName !== null && <>
              <label><span>Yeni proje türü</span><input maxLength={100} value={typeName} disabled={typeBusy}
                onChange={event => setTypeName(event.target.value)}
                onKeyDown={event => { if (event.key === "Enter") event.preventDefault(); }} /></label>
              <div className="project-type-actions">
                <button type="button" className="companies-secondary-btn" disabled={typeBusy || !typeName.trim()} onClick={addType}>Türü kaydet</button>
                <button type="button" className="companies-secondary-btn" disabled={typeBusy} onClick={() => { setTypeName(null); setTypeError(""); }}>Vazgeç</button>
              </div>
            </>}
            {typeError && <small role="alert">{typeError}</small>}
          </div>}
          {[["customerId", "Müşteri"], ["endCustomerId", "Ana müşteri"]].map(([name, label]) =>
            <label key={name}><span>{label}</span><select name={name} value={form[name]} onChange={change} required={name === "customerId"}>
              <option value="">{name === "customerId" ? "Müşteri seçin" : "Seçilmedi"}</option>
              {companies.map((company) => <option key={company.id} value={company.id}>{company.name}</option>)}
            </select></label>)}
        </div>
      </fieldset>
      {dates.map(([legend, fields]) => <fieldset key={legend} disabled={saving || !editable}>
        <legend>{legend}</legend>
        <div className="project-fields project-dates">{fields.map(([name, label]) =>
          <label key={name}><span>{label}</span><input type="date" name={name} value={form[name]} onChange={change} /></label>)}</div>
      </fieldset>)}
      <fieldset disabled={saving || !editable}>
        <legend>Proje durumu</legend>
        <label className="project-completion-toggle">
          <input type="checkbox" checked={form.isCompleted} onChange={(event) => {
            const isCompleted = event.target.checked;
            setForm((current) => ({ ...current, isCompleted, completedOn: isCompleted ? current.completedOn : "" }));
          }} />
          <span>Tamamlandı</span>
        </label>
        {form.isCompleted && <div className="project-fields">
          <label><span>Tamamlanma tarihi</span>
            <input name="completedOn" type="date" value={form.completedOn} onChange={change} required />
          </label>
        </div>}
        <small>Durum ve tarih, projeyi kaydettiğinizde listeye yansır.</small>
      </fieldset>
      <fieldset disabled={saving || !editable}>
        <legend>Referanslar</legend>
        <div className="project-mold-heading">
          <small>Her referans için ayrı bir JPG, PNG veya WebP ekleyebilirsiniz (en fazla 2 MB).</small>
          {editable && <button type="button" className="companies-secondary-btn" disabled={form.references.length >= 6}
            onClick={() => {
              const row = { key: crypto.randomUUID(), referenceNumber: "", image: null };
              setForm((current) => ({ ...current, references: [...current.references, row] }));
            }}>Referans ekle</button>}
        </div>
        {form.references.map((reference, index) => <ProjectReferenceField key={reference.key}
          reference={reference} index={index} editable={editable}
          onReading={(delta) => setReadingCount((count) => count + delta)}
          onChange={(patch) => setForm((current) => ({ ...current,
            references: current.references.map((row) => row.key === reference.key ? { ...row, ...patch } : row),
          }))}
          onRemove={() => setForm((current) => ({ ...current,
            references: current.references.filter((row) => row.key !== reference.key),
          }))} />)}
      </fieldset>
      {id && can("contracts.view") && <ProjectContracts id={id} molds={project.molds ?? []} companies={companies} />}
      <ProjectMoldsFields molds={form.molds} companies={companies} operationTypes={operationTypes} contractTypes={typeOptions}
        editable={editable} disabled={saving || !editable}
        onChange={(molds) => setForm((current) => ({ ...current, molds }))} />
      {editable && <div className="company-form-actions"><button type="submit" className="companies-primary-btn" disabled={saving || typeBusy || readingCount > 0}>
        {saving ? "Kaydediliyor…" : "Kaydet"}
      </button></div>}
    </form>
  );
}
