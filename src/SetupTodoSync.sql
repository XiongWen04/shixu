begin;
create table public.shixu_todo_sync (
    user_id uuid primary key references auth.users(id) on delete cascade,
    revision text not null check (revision ~ '^[a-f0-9]{32}$'),
    payload text not null check (
        octet_length(payload) <= 20971520 and
        jsonb_typeof(payload::jsonb) = 'object'
    )
);
alter table public.shixu_todo_sync enable row level security;
revoke all on public.shixu_todo_sync from anon, authenticated;
grant select, insert, update on public.shixu_todo_sync to authenticated;
create policy own_todo_read on public.shixu_todo_sync for select
    to authenticated using ((select auth.uid()) = user_id);
create policy own_todo_insert on public.shixu_todo_sync for insert
    to authenticated with check ((select auth.uid()) = user_id);
create policy own_todo_update on public.shixu_todo_sync for update
    to authenticated using ((select auth.uid()) = user_id)
    with check ((select auth.uid()) = user_id);
commit;
