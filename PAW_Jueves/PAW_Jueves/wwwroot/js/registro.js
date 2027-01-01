// Autocompleta el nombre a partir de la cédula (padrón público de apis.gometa.org).
let consultaCedula; // AbortController de la consulta en curso

async function ConsultarNombrePersona(idIdentificacion = "Identificacion", idNombre = "NombreCompleto") {
    const campo = document.getElementById(idIdentificacion);
    const identificacion = campo.value.trim();

    consultaCedula?.abort(); // cancela la consulta anterior para que no pise a la nueva
    if (!/^\d{9,12}$/.test(identificacion)) return; // solo cédulas numéricas salen a la API

    consultaCedula = new AbortController();
    try {
        const resp = await fetch(`https://apis.gometa.org/cedulas/${identificacion}`, { signal: consultaCedula.signal });
        if (!resp.ok) return;
        const datos = await resp.json();

        // Solo rellena si lo encontró y la cédula no cambió mientras se consultaba.
        if (datos.resultcount >= 1 && datos.nombre && campo.value.trim() === identificacion) {
            document.getElementById(idNombre).value = datos.nombre;
        }
    } catch {
        // Cancelada, sin internet o API caída: el usuario escribe el nombre a mano.
    }
}
