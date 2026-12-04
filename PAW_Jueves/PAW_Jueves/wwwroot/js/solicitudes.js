// Vista previa del PDF elegido en Solicitudes/Nueva (no sube nada: usa una URL local del navegador).
(function () {
  const input = document.getElementById('archivo');
  const vista = document.getElementById('vista-pdf');
  if (!input || !vista) return;

  input.addEventListener('change', function () {
    const archivo = this.files[0];
    if (vista.src) URL.revokeObjectURL(vista.src);
    vista.src = archivo ? URL.createObjectURL(archivo) + '#toolbar=0&navpanes=0&view=FitH' : '';
    vista.classList.toggle('d-none', !archivo);
  });
})();
