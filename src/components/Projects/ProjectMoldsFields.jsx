import { inHouseSupplier, moldDateFields, newMold, newOperation, newSupplier, nextMoldNumber } from "../../services/projectMolds";

const remove = (items, key) => items.filter((item) => item.key !== key);
const edit = (items, key, patch) => items.map((item) => item.key === key ? { ...item, ...patch } : item);

export default function ProjectMoldsFields({ molds, companies, operationTypes, contractTypes, editable, disabled, onChange }) {
  const sortedTypes = [...operationTypes].sort((a, b) => a.name.localeCompare(b.name, "tr"));
  const changeMold = (number, patch) => onChange(molds.map((mold) => mold.number === number ? { ...mold, ...patch } : mold));
  return (
    <fieldset disabled={disabled} className="project-molds">
      <legend>Kalıplar</legend>
      <div className="project-mold-heading">
        <span>{molds.length ? `${molds.length} kalıp` : "Henüz kalıp eklenmedi."}</span>
        {editable && <button type="button" className="companies-secondary-btn" disabled={molds.length >= 50}
          onClick={() => onChange([...molds, newMold(nextMoldNumber(molds))])}>Kalıp ekle</button>}
      </div>
      {molds.map((mold) => <section className="project-mold-card" key={mold.number}>
        <div className="project-mold-heading">
          <h3>Kalıp {mold.number}</h3>
          {editable && <button type="button" className="companies-secondary-btn" onClick={() => {
            if (window.confirm(`Kalıp ${mold.number}, operasyonları ve tedarikçileriyle birlikte formdan kaldırılsın mı? Değişiklik Kaydet’e bastığınızda uygulanır.`))
              onChange(molds.filter((item) => item.number !== mold.number));
          }}>Kalıbı kaldır</button>}
        </div>
        <div className="project-fields project-dates">{moldDateFields.map(([name, label]) =>
          <label key={name}><span>{label}</span><input type="date" value={mold[name] || ""}
            onChange={(event) => changeMold(mold.number, { [name]: event.target.value })} /></label>)}</div>
        <div className="project-mold-heading">
          <h4>Operasyonlar</h4>
          {editable && <button type="button" className="companies-secondary-btn" disabled={mold.operations.length >= 50}
            onClick={() => changeMold(mold.number, { operations: [...mold.operations, newOperation(mold.operations)] })}>Operasyon ekle</button>}
        </div>
        {!mold.operations.length && <small>Henüz operasyon yok.</small>}
        {mold.operations.map((op) => <div className="project-operation-row" key={op.key}>
          <label><span>OP numarası</span><input type="number" min="1" max="2147483647" step="1" required value={op.number}
            onChange={(event) => changeMold(mold.number, { operations: edit(mold.operations, op.key, { number: event.target.value }) })} /></label>
          <label><span>Operasyon türü</span><select required value={op.operationTypeId}
            onChange={(event) => changeMold(mold.number, { operations: edit(mold.operations, op.key, { operationTypeId: event.target.value }) })}>
            <option value="">Tür seçin</option>
            {sortedTypes.map((type) => <option key={type.id} value={type.id}>{type.name}</option>)}
          </select></label>
          {editable && <button type="button" className="companies-secondary-btn" aria-label={`Kalıp ${mold.number} OP${op.number} operasyonunu kaldır`}
            onClick={() => changeMold(mold.number, { operations: remove(mold.operations, op.key) })}>Kaldır</button>}
        </div>)}
        <div className="project-mold-heading">
          <h4>Tedarikçiler</h4>
          {editable && <button type="button" className="companies-secondary-btn" disabled={mold.suppliers.length >= 50}
            onClick={() => changeMold(mold.number, { suppliers: [...mold.suppliers, newSupplier()] })}>Tedarikçi ekle</button>}
        </div>
        {!mold.suppliers.length && <small>Henüz tedarikçi ataması yok.</small>}
        {mold.suppliers.map((supplier, index) => <div className="project-supplier-row" key={supplier.key}>
          <label><span>Tedarikçi {index + 1}</span><select required value={supplier.selection}
            onChange={(event) => changeMold(mold.number, { suppliers: edit(mold.suppliers, supplier.key, { selection: event.target.value }) })}>
            <option value="">Tedarikçi seçin</option>
            <option value={inHouseSupplier}>DNA — İç üretim</option>
            {companies.map((company) => <option key={company.id} value={company.id}>{company.name}</option>)}
          </select></label>
          <label><span>Planlanan sözleşme türü</span><select value={supplier.contractTypeId || ""}
            onChange={event => changeMold(mold.number, { suppliers: edit(mold.suppliers, supplier.key, { contractTypeId: event.target.value }) })}>
            <option value="">{supplier.selection === inHouseSupplier ? "Uygulanmaz" : "Seçilmedi"}</option>
            {contractTypes.map(type => <option key={type.id} value={type.id}>{type.name}</option>)}
          </select></label>
          {editable && <button type="button" className="companies-secondary-btn" aria-label={`Kalıp ${mold.number} tedarikçi ${index + 1} atamasını kaldır`}
            onClick={() => changeMold(mold.number, { suppliers: remove(mold.suppliers, supplier.key) })}>Kaldır</button>}
        </div>)}
      </section>)}
    </fieldset>
  );
}
