// Chat de las solicitudes. Se carga en todas las páginas: en la del chat maneja la conversación y en
// las demás solo cuenta los mensajes nuevos en el menú.
(() => {
  const config = document.currentScript.dataset;
  if (!window.signalR) return;

  const panel = document.getElementById('chat');
  const contador = document.querySelector('[data-chat-contador]');
  let sala = null;

  const pintarContador = n => {
    sessionStorage.setItem('chatNuevos', n);
    contador.textContent = n > 99 ? '99+' : n;
    contador.classList.toggle('d-none', n === 0);
  };
  pintarContador(panel ? 0 : Number(sessionStorage.getItem('chatNuevos') || 0));

  const conexion = new signalR.HubConnectionBuilder()
    .withUrl(config.urlHub, {
      withCredentials: false,
      // Se pide un ticket nuevo en cada conexión o reconexión
      accessTokenFactory: async () => {
        const respuesta = await fetch(config.urlTicket, { headers: { Accept: 'application/json' } });
        return respuesta.ok ? (await respuesta.json()).ticket : '';
      }
    })
    .withAutomaticReconnect()
    .build();

  conexion.on('NuevoMensaje', idSolicitud => {
    if (!panel) return pintarContador(Number(sessionStorage.getItem('chatNuevos') || 0) + 1);
    if (idSolicitud !== sala) panel.querySelector(`[data-sala="${idSolicitud}"] [data-nuevo]`)?.classList.remove('d-none');
  });

  if (!panel) {
    conexion.start().catch(() => { });
    return;
  }

  const lista = document.getElementById('chat-mensajes');
  const estado = document.getElementById('chat-estado');
  const error = document.getElementById('chat-error');
  const formulario = document.getElementById('chat-formulario');
  const texto = document.getElementById('chat-texto');
  const yo = Number(panel.dataset.usuario);

  const mostrarError = mensaje => {
    error.textContent = mensaje;
    error.classList.toggle('d-none', !mensaje);
  };

  // Todo con textContent: un mensaje con HTML se muestra como texto (sin XSS).
  const agregar = m => {
    if (lista.querySelector(`[data-mensaje="${m.idMensaje}"]`)) return;
    const propio = m.idUsuario === yo;
    const fila = document.createElement('div');
    fila.className = `d-flex mb-2 ${propio ? 'justify-content-end' : 'justify-content-start'}`;
    fila.dataset.mensaje = m.idMensaje;
    const burbuja = document.createElement('div');
    burbuja.className = `rounded p-2 ${propio ? 'bg-success text-white' : 'border'}`;
    burbuja.style.maxWidth = '80%';
    const cuerpo = document.createElement('div');
    cuerpo.textContent = m.mensaje;
    cuerpo.style.whiteSpace = 'pre-wrap';
    cuerpo.style.overflowWrap = 'anywhere';
    const pie = document.createElement('small');
    pie.className = 'opacity-75';
    pie.textContent = `${propio ? 'Usted' : m.nombreUsuario} · ${new Date(m.fechaHora).toLocaleString('es-CR', { dateStyle: 'short', timeStyle: 'short' })}`;
    burbuja.append(cuerpo, pie);
    fila.append(burbuja);
    lista.append(fila);
    lista.scrollTop = lista.scrollHeight;
  };

  conexion.on('Mensaje', m => { if (m.idSolicitud === sala) agregar(m); });
  conexion.onreconnecting(() => estado.textContent = 'Reconectando…');
  conexion.onreconnected(async () => {
    estado.textContent = 'Conectado';
    if (sala) await abrir(panel.querySelector(`[data-sala="${sala}"]`));
  });
  conexion.onclose(() => estado.textContent = 'Desconectado. Recargue la página.');

  const inicio = conexion.start();
  inicio.then(() => estado.textContent = 'Conectado')
    .catch(() => mostrarError('No se pudo conectar con el chat. Recargue la página.'));

  async function abrir(boton) {
    sala = Number(boton.dataset.sala);
    panel.querySelectorAll('[data-sala]').forEach(b => b.classList.toggle('active', b === boton));
    boton.querySelector('[data-nuevo]').classList.add('d-none');
    document.getElementById('chat-titulo').textContent = boton.dataset.interlocutor;
    mostrarError('');
    lista.replaceChildren();
    try {
      await inicio;
      const elegida = sala;
      await conexion.invoke('Unirse', elegida);
      const respuesta = await fetch(`${panel.dataset.urlMensajes}/${elegida}`, { headers: { Accept: 'application/json' } });
      if (!respuesta.ok) throw new Error();
      const historial = await respuesta.json();
      if (elegida !== sala) return; // ya cambió de conversación
      // Se vuelve a pintar en orden, sin perder lo que llegó en vivo mientras se cargaba
      const vivos = [...lista.children];
      lista.replaceChildren();
      historial.forEach(agregar);
      vivos.filter(v => !lista.querySelector(`[data-mensaje="${v.dataset.mensaje}"]`)).forEach(v => lista.append(v));
      formulario.querySelectorAll('input, button').forEach(e => e.disabled = false);
      texto.focus();
    } catch {
      mostrarError('No se pudo abrir la conversación.');
    }
  }

  panel.querySelectorAll('[data-sala]').forEach(b => b.addEventListener('click', () => abrir(b)));

  formulario.querySelectorAll('[data-emoji]').forEach(b => b.addEventListener('click', () => {
    texto.setRangeText(b.dataset.emoji, texto.selectionStart, texto.selectionEnd, 'end');
    texto.focus();
  }));

  formulario.addEventListener('submit', async e => {
    e.preventDefault();
    const mensaje = texto.value.trim();
    if (!mensaje || !sala) return;
    mostrarError('');
    texto.value = '';
    try {
      await conexion.invoke('Enviar', sala, mensaje);
    } catch (ex) {
      texto.value = mensaje;
      mostrarError(ex.message.split('HubException: ')[1] ?? 'No se pudo enviar el mensaje.');
    }
  });

  const inicial = panel.querySelector(`[data-sala="${panel.dataset.seleccionada}"]`);
  if (inicial) abrir(inicial);
})();
