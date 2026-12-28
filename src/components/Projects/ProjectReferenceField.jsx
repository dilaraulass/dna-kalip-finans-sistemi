import { useState } from "react";

const imageTypes = ["image/jpeg", "image/png", "image/webp"];

export default function ProjectReferenceField({ reference, index, editable, onChange, onRemove, onReading }) {
  const [error, setError] = useState("");
  const [reading, setReading] = useState(false);

  async function readImage(event) {
    const file = event.target.files?.[0];
    event.target.value = "";
    if (!file) return;
    if (!imageTypes.includes(file.type) || file.size > 2_000_000 || !file.size) {
      setError("En fazla 2 MB boyutunda bir JPG, PNG veya WebP seçin.");
      return;
    }
    setError("");
    setReading(true);
    onReading(1);
    try {
      const image = await new Promise((resolve, reject) => {
        const reader = new FileReader();
        reader.onload = () => resolve(String(reader.result));
        reader.onerror = reject;
        reader.onabort = reject;
        reader.readAsDataURL(file);
      });
      const preview = new Image();
      preview.src = image;
      await preview.decode();
      onChange({ image });
    } catch {
      setError("Görsel açılamadı. Başka bir dosya seçin.");
    } finally {
      setReading(false);
      onReading(-1);
    }
  }

  return <section className="project-mold-card">
    <div className="project-mold-heading">
      <h3>Referans {index + 1}</h3>
      {editable && <button type="button" className="companies-secondary-btn" disabled={reading}
        onClick={onRemove}>Referansı kaldır</button>}
    </div>
    <label><span>Referans numarası</span><input required maxLength={150} value={reference.referenceNumber}
      onChange={(event) => onChange({ referenceNumber: event.target.value })} /></label>
    {reference.image && <img className="project-reference-image" src={reference.image}
      alt={reference.referenceNumber ? `${reference.referenceNumber} referans görseli` : "Referans görseli"} />}
    {editable && <>
      <label><span>{reference.image ? "Görseli değiştir" : "Referans görseli (isteğe bağlı)"}</span>
        <input type="file" accept={imageTypes.join(",")} disabled={reading} onChange={readImage} /></label>
      {reference.image && <button type="button" className="companies-secondary-btn" disabled={reading}
        onClick={() => { setError(""); onChange({ image: null }); }}>Görseli kaldır</button>}
    </>}
    {reading && <small role="status">Görsel hazırlanıyor…</small>}
    {error && <small role="alert">{error}</small>}
  </section>;
}
