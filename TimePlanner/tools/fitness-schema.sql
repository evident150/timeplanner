-- Run once in Supabase SQL Editor to enable account-private fitness logging.
create table if not exists public.fitness_plans (
  id uuid primary key default gen_random_uuid(),
  user_id uuid not null references auth.users(id) on delete cascade default auth.uid(),
  name text not null,
  exercises jsonb not null default '[]'::jsonb,
  created_at timestamptz not null default now()
);

create table if not exists public.fitness_sessions (
  id text primary key,
  user_id uuid not null references auth.users(id) on delete cascade default auth.uid(),
  plan_id uuid references public.fitness_plans(id) on delete set null,
  plan_name text not null,
  started_at timestamptz not null,
  ended_at timestamptz,
  sets jsonb not null default '[]'::jsonb
);

alter table public.fitness_plans enable row level security;
alter table public.fitness_sessions enable row level security;

drop policy if exists fitness_plans_self on public.fitness_plans;
create policy fitness_plans_self on public.fitness_plans for all to authenticated
  using (user_id = auth.uid()) with check (user_id = auth.uid());
drop policy if exists fitness_sessions_self on public.fitness_sessions;
create policy fitness_sessions_self on public.fitness_sessions for all to authenticated
  using (user_id = auth.uid()) with check (user_id = auth.uid());

grant select, insert, update, delete on public.fitness_plans to authenticated;
grant select, insert, update, delete on public.fitness_sessions to authenticated;
