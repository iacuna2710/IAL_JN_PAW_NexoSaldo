// Vista previa del PDF elegido en Solicitudes/Nueva (no sube nada: usa una URL local del navegador).
// También frena archivos de más de 5 MB antes de enviarlos: el servidor corta la petición si es muy
// grande y el usuario vería la página genérica de error en vez del mensaje.
(function () {
  const input = document.getElementById('archivo');
  const vista = document.getElementById('vista-pdf');
  if (!input || !vista) return;

  const MAXIMO = 5 * 1024 * 1024;

  input.addEventListener('change', function () {
    const archivo = this.files[0];
    const muyGrande = !!archivo && archivo.size > MAXIMO;
    this.setCustomValidity(muyGrande ? 'El PDF no puede pesar más de 5 MB' : '');
    if (muyGrande) this.reportValidity();

    if (vista.src) URL.revokeObjectURL(vista.src);
    const mostrar = archivo && !muyGrande;
    vista.src = mostrar ? URL.createObjectURL(archivo) + '#toolbar=0&navpanes=0&view=FitH' : '';
    vista.classList.toggle('d-none', !mostrar);
  });
})();
