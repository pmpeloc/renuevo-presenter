# Presentaciones HTML con vista moderador

## Objetivo

Proyectar una presentación HTML (con animaciones) desde Renuevo. El predicador ve en el
celular la diapositiva actual, el apunte de esa diapositiva en letra grande y una tira
de miniaturas con las diapositivas anteriores y siguientes.

## Contrato del deck (lo genera raices-1)

- Es una carpeta autocontenida: sin rutas `../`. Puede usar Google Fonts; sin internet,
  quedan las fuentes de reserva.
- Contiene un único `.html` con `section.slide`, que es el entry.
- Cada `section.slide` puede tener `<aside class="notes">` con el texto del bosquejo para
  esa diapositiva. El CSS del deck lo oculta.
- `#N` (desde 1) muestra la diapositiva N, tanto al cargar como ante `hashchange`.

## Flujo

1. Operador: "+ Agregar HTML" abre un selector de carpeta (`webkitdirectory`).
   - El cliente busca el HTML con `.slide`, cuenta las diapositivas y extrae las notas
     como texto plano con viñetas.
   - Después hace `POST /api/decks/upload`, multipart con `files` (nombre = ruta
     relativa), `entry`, `title` y `notes` (JSON).
2. Host:
   - Valida cada ruta: rechaza rutas absolutas y `..`, y verifica que quede dentro del
     directorio.
   - El id es sha256 de rutas + contenidos. Copia a `%APPDATA%\RenuevoPresenter\decks\{id}\`
     (o a `RENUEVO_DECKS`) y escribe `deck.json` con title, entry y notes.
   - Agrega el ítem `html` al servicio.
   - Sirve los archivos estáticos en `/decks`.
3. `POST /api/projection/deck {id, index}`: arma un `LiveItem` de kind `html` con una
   diapositiva por nota (texto = apunte) y `Url = /decks/{id}/{entry}`. Igual que con
   pptx, quita el fondo.
4. Salida pública: iframe `sandbox="allow-scripts"` (origen opaco, sin acceso a `/api`)
   con `src = url#N`. Al cambiar el índice solo cambia el hash.
5. Remoto: con un ítem `html` en vivo cambia a vista moderador. Arriba, la diapositiva
   (iframe); en el medio, el apunte con autoajuste de letra (`fitFontSize`) y scroll si
   no entra; abajo, la tira horizontal de miniaturas (iframes lazy, tocar = ir a esa
   diapositiva); al pie, Anterior/Siguiente y Pantalla negra. Los chips del servicio
   quedan detrás de un botón para no robar espacio.
6. Escenario: muestra `currentText`, que es el apunte, y sirve como monitor de
   confianza.

## Fuera de alcance

- Pasos o fragmentos dentro de una diapositiva.
- Formato rico en el apunte (negritas): se muestra como texto plano.
- Sync del deck a la nube (queda local, como pptx).
