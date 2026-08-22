# Setup de Supabase para la Etapa 8 (lo hace el dueño, ~10 minutos)

La etapa de sincronización está bloqueada hasta tener esto. Pasos:

## 1. Crear el proyecto

1. Entrar a https://supabase.com → New project (plan gratuito alcanza).
2. Elegir región cercana (South America / São Paulo).
3. Guardar la **URL del proyecto** y la **clave anónima** (Settings → API
   → `anon public`). Esas dos cosas son las que me tenés que pasar.
   **No** pasar la `service_role`.

## 2. Crear el esquema

En SQL Editor, pegar y ejecutar:

```sql
create table public.songs (
  id uuid primary key,
  title text not null,
  lyrics text not null,
  updated_at timestamptz not null default now(),
  deleted_at timestamptz null
);

create table public.media (
  id uuid primary key,
  hash text not null unique,
  kind text not null,
  original_name text not null,
  file text null,
  updated_at timestamptz not null default now(),
  deleted_at timestamptz null
);

create table public.bible_versions (
  code text primary key,
  name text not null,
  storage_path text not null,
  updated_at timestamptz not null default now()
);

create table public.app_settings (
  key text primary key,
  value jsonb not null,
  updated_at timestamptz not null default now()
);

-- Código de iglesia: una sola fila secreta que valida el acceso.
create table public.church (
  id int primary key default 1,
  access_code text not null
);

alter table public.songs enable row level security;
alter table public.media enable row level security;
alter table public.bible_versions enable row level security;
alter table public.app_settings enable row level security;
alter table public.church enable row level security;

-- Permisos de tabla para el rol anon (RLS decide después fila por fila).
grant usage on schema public to anon;
grant select, insert, update, delete
  on public.songs, public.media, public.bible_versions, public.app_settings
  to anon;

-- Toda operación exige el código correcto en el header de la petición.
-- security definer: la función lee church con privilegios del dueño;
-- anon no tiene grant sobre esa tabla y no puede leerla directamente.
create or replace function public.has_church_code() returns boolean
language sql stable security definer set search_path = public as $$
  select exists (
    select 1 from public.church
    where access_code = current_setting('request.headers', true)::json->>'x-church-code'
  );
$$;

create policy "songs_all" on public.songs for all
  using (public.has_church_code()) with check (public.has_church_code());
create policy "media_all" on public.media for all
  using (public.has_church_code()) with check (public.has_church_code());
create policy "bibles_all" on public.bible_versions for all
  using (public.has_church_code()) with check (public.has_church_code());
create policy "settings_all" on public.app_settings for all
  using (public.has_church_code()) with check (public.has_church_code());
-- church no tiene políticas: nadie la lee ni escribe con la clave anónima.

insert into public.church (access_code) values ('ELEGIR_UN_CODIGO');
```

Reemplazar `ELEGIR_UN_CODIGO` por el código de iglesia real (el mismo que
se configura en Ajustes de la app). Cambiarlo acá invalida todas las
instalaciones, como quedó decidido.

## 3. Storage

1. Storage → New bucket → nombre `media`, **privado**.
2. New bucket → nombre `bibles`, **privado**.
3. Las políticas de Storage NO se pueden crear por SQL en proyectos nuevos
   ("must be owner of table objects"); se crean desde la interfaz:
   Storage → Policies → bajo cada bucket → New policy → "from scratch":
   - Nombre: `media_rw` (y `bibles_rw` en el otro bucket)
   - Operaciones: SELECT, INSERT, UPDATE y DELETE
   - Target roles: `anon`
   - Expresión (USING y WITH CHECK): `public.has_church_code()`

## 4. Realtime

Database → Replication → habilitar realtime para `songs`, `media`,
`bible_versions` y `app_settings`.

## 5. Pasarme

- URL del proyecto (https://xxxx.supabase.co)
- Clave anónima (`anon public`)
- Confirmación de que el código en la tabla `church` es el mismo que vas
  a usar en la app.

Con eso implemento la etapa 8: pull inicial + Realtime, cola de push,
conflictos lado a lado, descarga de medios por hash y sync de
fuente/tamaño/posición.

Nota: el esquema de arriba es mi propuesta inicial; si al implementar la
etapa 8 hace falta ajustar algo (columnas, índices, políticas), te dejo
el SQL de migración correspondiente en este mismo archivo.
