begin;

-- ---------------------------------------------------------------------
-- 1. Tables
-- ---------------------------------------------------------------------
create table public.profiles (
  user_id             uuid primary key references auth.users (id) on delete cascade,
  username            text not null,
  email               text,
  location            text,
  bio                 text,
  avatar_url          text,
  favorite_categories text[] not null default '{}',
  role                text not null default 'buyer'
                        constraint profiles_role_check check (role in ('buyer', 'seller', 'admin')),
  created_at          timestamptz not null default now(),
  approval_status     text default 'APPROVED',
  is_suspended        boolean default false,
  suspension_reason   text,
  appeal_status       text default 'NONE',      -- 'NONE', 'PENDING', 'SUBMITTED'
  appeal_reason       text
);
create unique index profiles_username_lower_key on public.profiles (lower(username));

create table public.items (
  id                     uuid primary key default gen_random_uuid(),
  user_id                uuid not null references public.profiles (user_id) on delete cascade,
  title                  text not null,
  description            text,
  category               text not null default 'Other',
  image_url              text not null default '',
  purchase_price         numeric(12, 2) check (purchase_price is null or purchase_price >= 0),
  asking_price           numeric(12, 2) check (asking_price is null or asking_price >= 0),
  estimated_market_price numeric(12, 2) check (estimated_market_price is null or estimated_market_price >= 0),
  ebay_search_query      text,
  last_price_sync        timestamptz,
  status                 text not null default 'DRAFT'
                           constraint items_status_check
                           check (status in ('AVAILABLE', 'DRAFT', 'PENDING', 'RESERVED', 'TRADED')),
  created_at             timestamptz not null default now(),
  updated_at             timestamptz not null default now(),
  condition              text,
  image_urls             text[] default '{}'
);
create index items_user_id_idx on public.items (user_id);
create index items_status_idx  on public.items (status);

create table public.price_history (
  id               bigint generated always as identity primary key,
  item_id          uuid not null references public.items (id) on delete cascade,
  user_id          uuid not null references public.profiles (user_id) on delete cascade,
  old_market_price numeric(12, 2),
  new_market_price numeric(12, 2) not null,
  price            numeric(12, 2) not null,
  price_delta      numeric(12, 2),
  is_price_drop    boolean not null default false,
  recorded_at      timestamptz not null default now()
);
create index price_history_item_idx on public.price_history (item_id, recorded_at);
create index price_history_user_idx on public.price_history (user_id, recorded_at);

create table public.trades (
  id                uuid primary key default gen_random_uuid(),
  proposer_id       uuid not null references public.profiles (user_id) on delete cascade,
  receiver_id       uuid not null references public.profiles (user_id) on delete cascade,
  meetup_location   text,
  meetup_time       timestamptz,
  status            text not null default 'PENDING'
                      constraint trades_status_check
                      check (status in ('PENDING', 'ACCEPTED', 'COMPLETED', 'DECLINED', 'CANCELLED')),
  created_at        timestamptz not null default now(),
  updated_at        timestamptz not null default now(),
  meetup_lat        double precision,
  meetup_lng        double precision,
  cash_offer_amount numeric(12, 2) check (cash_offer_amount is null or cash_offer_amount > 0),
  check (proposer_id <> receiver_id)
);
create index trades_proposer_idx on public.trades (proposer_id);
create index trades_receiver_idx on public.trades (receiver_id);

create table public.trade_items (
  id                 uuid primary key default gen_random_uuid(),
  trade_id           uuid not null references public.trades (id) on delete cascade,
  item_id            uuid not null references public.items (id) on delete cascade,
  offered_by_user_id uuid not null references public.profiles (user_id),
  unique (trade_id, item_id)
);
create index trade_items_trade_idx on public.trade_items (trade_id);
create index trade_items_item_idx  on public.trade_items (item_id);

create table public.wishlist_items (
  id         uuid primary key default gen_random_uuid(),
  user_id    uuid not null references public.profiles (user_id) on delete cascade,
  item_id    uuid not null references public.items (id) on delete cascade,
  created_at timestamptz not null default now(),
  unique (user_id, item_id)
);

create table public.item_messages (
  id         uuid primary key default gen_random_uuid(),
  item_id    uuid not null references public.items (id) on delete cascade,
  buyer_id   uuid not null references auth.users (id) on delete cascade,
  seller_id  uuid not null references auth.users (id) on delete cascade,
  sender_id  uuid not null references auth.users (id) on delete cascade,
  body       text not null check (char_length(trim(body)) > 0 and char_length(body) <= 1000),
  created_at timestamptz not null default now()
);
create index idx_item_messages_thread
  on public.item_messages (item_id, buyer_id, seller_id, created_at);

-- ---------------------------------------------------------------------
-- 2. Price history trigger (SECURITY DEFINER)
-- ---------------------------------------------------------------------
create or replace function public.record_price_history()
returns trigger
language plpgsql security definer set search_path = ''
as $$
declare
  v_old_price numeric(12, 2);
  v_delta     numeric(12, 2);
  v_is_drop   boolean := false;
begin
  if new.estimated_market_price is not null
     and (tg_op = 'INSERT' or new.estimated_market_price is distinct from old.estimated_market_price) then
    v_old_price := case when tg_op = 'UPDATE' then old.estimated_market_price else null end;

    if v_old_price is not null then
      v_delta := round((new.estimated_market_price - v_old_price)::numeric, 2);
      v_is_drop := (v_delta < 0);
    end if;

    insert into public.price_history (
      item_id,
      user_id,
      old_market_price,
      new_market_price,
      price,
      price_delta,
      is_price_drop
    )
    values (
      new.id,
      new.user_id,
      v_old_price,
      new.estimated_market_price,
      new.estimated_market_price,
      v_delta,
      v_is_drop
    );
  end if;
  return new;
end;
$$;

create trigger items_record_price_history
  after insert or update of estimated_market_price on public.items
  for each row execute function public.record_price_history();

-- ---------------------------------------------------------------------
-- 3. Storage bucket
-- ---------------------------------------------------------------------
insert into storage.buckets (id, name, public)
values ('item-images', 'item-images', true)
on conflict (id) do nothing;

-- ---------------------------------------------------------------------
-- 4. Helper functions (SECURITY DEFINER => avoids RLS recursion)
-- ---------------------------------------------------------------------
create or replace function public.get_my_role()
returns text
language sql stable security definer set search_path = ''
as $$
  select coalesce((select p.role from public.profiles p where p.user_id = auth.uid()), 'buyer');
$$;

create or replace function public.is_admin()
returns boolean
language sql stable security definer set search_path = ''
as $$ select public.get_my_role() = 'admin'; $$;

create or replace function public.can_list_items()
returns boolean
language sql stable security definer set search_path = ''
as $$ select public.get_my_role() in ('seller', 'admin'); $$;

create or replace function public.is_trade_participant(p_trade uuid)
returns boolean
language sql stable security definer set search_path = ''
as $$
  select exists (
    select 1 from public.trades t
     where t.id = p_trade
       and (t.proposer_id = auth.uid() or t.receiver_id = auth.uid())
  );
$$;

create or replace function public.can_see_item_via_trade(p_item uuid)
returns boolean
language sql stable security definer set search_path = ''
as $$
  select exists (
    select 1 from public.trade_items ti
      join public.trades t on t.id = ti.trade_id
     where ti.item_id = p_item
       and (t.proposer_id = auth.uid() or t.receiver_id = auth.uid())
  );
$$;

create or replace function public.item_in_any_trade(p_item uuid)
returns boolean
language sql stable security definer set search_path = ''
as $$ select exists (select 1 from public.trade_items ti where ti.item_id = p_item); $$;

revoke all on function public.get_my_role(), public.is_admin(), public.can_list_items(),
  public.is_trade_participant(uuid), public.can_see_item_via_trade(uuid),
  public.item_in_any_trade(uuid) from public, anon;
grant execute on function public.get_my_role(), public.is_admin(), public.can_list_items(),
  public.is_trade_participant(uuid), public.can_see_item_via_trade(uuid),
  public.item_in_any_trade(uuid) to authenticated;

-- ---------------------------------------------------------------------
-- 5. Signup trigger & role guard
-- ---------------------------------------------------------------------
create or replace function public.handle_new_user()
returns trigger
language plpgsql security definer set search_path = ''
as $$
declare
  v_base     text;
  v_username text;
begin
  v_base := left(coalesce(nullif(trim(new.raw_user_meta_data ->> 'username'), ''),
                          nullif(split_part(coalesce(new.email, ''), '@', 1), ''),
                          'collector'), 43);
  v_username := v_base;
  if exists (select 1 from public.profiles where lower(username) = lower(v_username)) then
    v_username := v_base || '_' || left(replace(new.id::text, '-', ''), 6);
  end if;

  insert into public.profiles (user_id, username, email, location, role)
  values (
    new.id,
    v_username,
    new.email,
    nullif(trim(new.raw_user_meta_data ->> 'location'), ''),
    case when new.raw_user_meta_data ->> 'role' = 'seller' then 'seller' else 'buyer' end
  )
  on conflict (user_id) do nothing;

  return new;
end;
$$;

create trigger on_auth_user_created
  after insert on auth.users
  for each row execute function public.handle_new_user();

create or replace function public.profiles_guard_role()
returns trigger
language plpgsql security definer set search_path = ''
as $$
begin
  if tg_op = 'INSERT' then
    if new.role = 'admin' and auth.uid() is not null and not public.is_admin() then
      raise exception 'Only admins can assign the admin role' using errcode = '42501';
    end if;
    return new;
  end if;

  new.user_id := old.user_id;

  if new.role is distinct from old.role then
    if auth.uid() is not null
       and coalesce(current_setting('app.role_change_ok', true), '') <> '1'
       and not public.is_admin() then
      raise exception 'Only admins can change roles' using errcode = '42501';
    end if;
  end if;
  return new;
end;
$$;

create trigger profiles_guard_role
  before insert or update on public.profiles
  for each row execute function public.profiles_guard_role();

-- ---------------------------------------------------------------------
-- 6. Profile RPCs & backfill of existing auth users
-- ---------------------------------------------------------------------
create or replace function public.ensure_my_profile()
returns void
language plpgsql security definer set search_path = ''
as $$
declare
  v_uid      uuid := auth.uid();
  u          auth.users;
  v_base     text;
  v_username text;
begin
  if v_uid is null then raise exception 'Not signed in' using errcode = '28000'; end if;
  if exists (select 1 from public.profiles where user_id = v_uid) then return; end if;

  select * into u from auth.users where id = v_uid;
  v_base := left(coalesce(nullif(trim(u.raw_user_meta_data ->> 'username'), ''),
                          nullif(split_part(coalesce(u.email, ''), '@', 1), ''),
                          'collector'), 43);
  v_username := v_base;
  if exists (select 1 from public.profiles where lower(username) = lower(v_username)) then
    v_username := v_base || '_' || left(replace(v_uid::text, '-', ''), 6);
  end if;

  insert into public.profiles (user_id, username, email, role)
  values (v_uid, v_username, u.email, 'buyer')
  on conflict (user_id) do nothing;
end;
$$;

create or replace function public.become_seller()
returns text
language plpgsql security definer set search_path = ''
as $$
begin
  if auth.uid() is null then raise exception 'Not signed in' using errcode = '28000'; end if;
  perform set_config('app.role_change_ok', '1', true);
  update public.profiles set role = 'seller'
   where user_id = auth.uid() and role = 'buyer';
  return public.get_my_role();
end;
$$;

create or replace function public.admin_set_user_role(p_user uuid, p_role text)
returns void
language plpgsql security definer set search_path = ''
as $$
begin
  if not public.is_admin() then
    raise exception 'Only admins can change roles' using errcode = '42501';
  end if;
  if p_role not in ('buyer', 'seller', 'admin') then
    raise exception 'Unknown role: %', p_role;
  end if;
  if p_user = auth.uid() and p_role <> 'admin' then
    raise exception 'You cannot remove your own admin access';
  end if;
  perform set_config('app.role_change_ok', '1', true);
  update public.profiles set role = p_role where user_id = p_user;
  if not found then raise exception 'User not found'; end if;
end;
$$;

revoke all on function public.ensure_my_profile(), public.become_seller(),
  public.admin_set_user_role(uuid, text) from public, anon;
grant execute on function public.ensure_my_profile(), public.become_seller(),
  public.admin_set_user_role(uuid, text) to authenticated;

insert into public.profiles (user_id, username, email, location, role)
select
  s.id,
  case
    when s.rn = 1
     and not exists (select 1 from public.profiles p2 where lower(p2.username) = lower(s.base_name))
    then s.base_name
    else s.base_name || '_' || left(replace(s.id::text, '-', ''), 6)
  end,
  s.email,
  s.user_location,
  s.user_role
from (
  select
    u.id,
    left(coalesce(nullif(trim(u.raw_user_meta_data ->> 'username'), ''),
                  nullif(split_part(coalesce(u.email, ''), '@', 1), ''),
                  'collector'), 43) as base_name,
    u.email,
    nullif(trim(u.raw_user_meta_data ->> 'location'), '') as user_location,
    case when u.raw_user_meta_data ->> 'role' = 'seller' then 'seller' else 'buyer' end as user_role,
    row_number() over (
      partition by lower(left(coalesce(nullif(trim(u.raw_user_meta_data ->> 'username'), ''),
                                     nullif(split_part(coalesce(u.email, ''), '@', 1), ''),
                                     'collector'), 43))
      order by u.created_at
    ) as rn
  from auth.users u
) s
on conflict (user_id) do nothing;

-- ---------------------------------------------------------------------
-- 7. Admin suspension & appeals
-- ---------------------------------------------------------------------
create or replace function public.admin_set_suspension(
  p_user      uuid,
  p_suspended boolean,
  p_reason    text
)
returns void
language plpgsql security definer set search_path = ''
as $$
begin
  if not public.is_admin() then
    raise exception 'Only admins can suspend or unsuspend users' using errcode = '42501';
  end if;

  update public.profiles
     set is_suspended      = p_suspended,
         suspension_reason = case when p_suspended then p_reason else null end,
         appeal_status     = 'NONE'
   where user_id = p_user;
end;
$$;

revoke all on function public.admin_set_suspension(uuid, boolean, text) from public, anon;
grant execute on function public.admin_set_suspension(uuid, boolean, text) to authenticated;

create or replace function public.submit_user_appeal()
returns void
language plpgsql security definer set search_path = ''
as $$
begin
  update public.profiles
     set appeal_status = 'PENDING'
   where user_id = auth.uid();
end;
$$;

create or replace function public.submit_user_appeal(p_user_id uuid)
returns void
language plpgsql security definer set search_path = ''
as $$
begin
  update public.profiles
     set appeal_status = 'PENDING'
   where user_id = p_user_id;
end;
$$;

grant execute on function public.submit_user_appeal(uuid) to authenticated;
grant execute on function public.submit_user_appeal(uuid) to service_role;

create or replace function public.submit_user_appeal_with_reason(p_user_id uuid, p_appeal_reason text)
returns void
language plpgsql security definer set search_path = ''
as $$
begin
  update public.profiles
     set appeal_status = 'PENDING',
         appeal_reason = p_appeal_reason
   where user_id = p_user_id;
end;
$$;

grant execute on function public.submit_user_appeal_with_reason(uuid, text) to authenticated;

-- ---------------------------------------------------------------------
-- 8. Row Level Security & public view (security invoker)
-- ---------------------------------------------------------------------
alter table public.profiles       enable row level security;
alter table public.items          enable row level security;
alter table public.price_history  enable row level security;
alter table public.trades         enable row level security;
alter table public.trade_items    enable row level security;
alter table public.wishlist_items enable row level security;
alter table public.item_messages  enable row level security;

create policy profiles_select_authenticated on public.profiles
  for select to authenticated using (true);
create policy profiles_update_own on public.profiles
  for update to authenticated
  using (user_id = auth.uid()) with check (user_id = auth.uid());
create policy profiles_update_admin on public.profiles
  for update to authenticated
  using (public.is_admin()) with check (public.is_admin());

create view public.public_profiles
  with (security_invoker = true)
as
  select user_id, username, location, avatar_url, role, bio, favorite_categories, created_at
    from public.profiles;

revoke all on public.public_profiles from public, anon;
grant select on public.public_profiles to authenticated;

create policy items_select on public.items
  for select to authenticated
  using (
    status = 'AVAILABLE'
    or user_id = auth.uid()
    or public.is_admin()
    or public.can_see_item_via_trade(id)
  );

create policy items_insert_own on public.items
  for insert to authenticated
  with check (
    user_id = auth.uid()
    and (
      status = 'DRAFT'
      or (status = 'AVAILABLE' and public.can_list_items())
    )
  );

create policy items_update_own on public.items
  for update to authenticated
  using (
    user_id = auth.uid()
    and (
      status = 'DRAFT'
      or (status = 'AVAILABLE' and public.can_list_items())
    )
  )
  with check (
    user_id = auth.uid()
    and (
      status = 'DRAFT'
      or (status = 'AVAILABLE' and public.can_list_items())
    )
  );

create policy items_delete_own on public.items
  for delete to authenticated
  using (
    user_id = auth.uid()
    and not public.item_in_any_trade(id)
    and (
      status = 'DRAFT'
      or (status = 'AVAILABLE' and public.can_list_items())
    )
  );

create policy items_admin_all on public.items
  for all to authenticated
  using (public.is_admin()) with check (public.is_admin());

create policy price_history_select_visible on public.price_history
  for select to authenticated
  using (
    user_id = auth.uid()
    or public.is_admin()
    or exists (select 1 from public.items i where i.id = price_history.item_id)
  );

create policy trades_select_participant on public.trades
  for select to authenticated
  using (proposer_id = auth.uid() or receiver_id = auth.uid() or public.is_admin());
create policy trades_admin_all on public.trades
  for all to authenticated
  using (public.is_admin()) with check (public.is_admin());

create policy trade_items_select_participant on public.trade_items
  for select to authenticated
  using (public.is_trade_participant(trade_id) or public.is_admin());
create policy trade_items_admin_all on public.trade_items
  for all to authenticated
  using (public.is_admin()) with check (public.is_admin());

create policy wishlist_own on public.wishlist_items
  for all to authenticated
  using (user_id = auth.uid()) with check (user_id = auth.uid());
create policy wishlist_admin_read on public.wishlist_items
  for select to authenticated
  using (public.is_admin());

-- Only the buyer or seller in a message thread can read, send or delete messages
create policy "Participants can read item messages"
  on public.item_messages
  for select
  using (auth.uid() = buyer_id or auth.uid() = seller_id);

create policy "Participants can send item messages"
  on public.item_messages
  for insert
  with check (
    auth.uid() = sender_id
    and (auth.uid() = buyer_id or auth.uid() = seller_id)
    and buyer_id <> seller_id
  );

create policy "Participants can delete item messages"
  on public.item_messages
  for delete
  to authenticated
  using (auth.uid() = buyer_id or auth.uid() = seller_id);

-- ---------------------------------------------------------------------
-- 9. Trade RPCs
--    propose_trade: multiple buyers can make offers on the same listing,
--                   with items, cash, or both.
--    respond_to_trade: ACCEPT reserves the listing and auto-declines
--                   competing offers; DECLINE can carry a reason.
-- ---------------------------------------------------------------------
create or replace function public.propose_trade(
  p_target_item       uuid,
  p_offered_items     uuid[] default '{}'::uuid[],
  p_meetup_location   text default '',
  p_meetup_time       timestamptz default (now() + interval '1 day'),
  p_cash_offer_amount numeric default null
)
returns uuid
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_uid         uuid := auth.uid();
  v_target      record;
  v_trade_id    uuid;
  v_offered_id  uuid;
  v_has_items   boolean;
  v_clean_cash  numeric(12, 2);
begin
  if v_uid is null then
    raise exception 'Not authenticated';
  end if;

  if length(trim(coalesce(p_meetup_location, ''))) = 0 then
    raise exception 'Meetup location is required';
  end if;

  v_has_items := (p_offered_items is not null and cardinality(p_offered_items) > 0);

  if not v_has_items then
    if p_cash_offer_amount is null or p_cash_offer_amount <= 0 then
      raise exception 'Enter a valid cash offer amount';
    end if;
    v_clean_cash := round(p_cash_offer_amount::numeric, 2);
  elsif p_cash_offer_amount is not null and p_cash_offer_amount > 0 then
    v_clean_cash := round(p_cash_offer_amount::numeric, 2);
  else
    v_clean_cash := null;
  end if;

  select * into v_target
    from public.items
   where id = p_target_item;

  if not found then
    raise exception 'Target listing not found';
  end if;

  if upper(coalesce(v_target.status, '')) <> 'AVAILABLE' then
    raise exception 'This listing is no longer accepting offers';
  end if;

  if v_target.user_id = v_uid then
    raise exception 'Cannot propose a trade on your own listing';
  end if;

  -- One active PENDING offer per buyer per listing
  if exists (
    select 1
      from public.trades t
      join public.trade_items ti on ti.trade_id = t.id
     where t.proposer_id = v_uid
       and upper(coalesce(t.status, '')) = 'PENDING'
       and ti.item_id = p_target_item
       and ti.offered_by_user_id = v_target.user_id
  ) then
    raise exception 'You already have a pending offer on this item';
  end if;

  insert into public.trades (
    proposer_id,
    receiver_id,
    status,
    meetup_location,
    meetup_time,
    cash_offer_amount,
    created_at,
    updated_at
  )
  values (
    v_uid,
    v_target.user_id,
    'PENDING',
    trim(p_meetup_location),
    p_meetup_time,
    v_clean_cash,
    now(),
    now()
  )
  returning id into v_trade_id;

  -- The requested item (owned by the listing seller)
  insert into public.trade_items (trade_id, item_id, offered_by_user_id)
  values (v_trade_id, v_target.id, v_target.user_id);

  -- Items offered by the buyer (none = cash-only offer)
  if v_has_items then
    foreach v_offered_id in array p_offered_items
    loop
      if v_offered_id is not null and v_offered_id <> v_target.id then
        perform 1
          from public.items i
         where i.id = v_offered_id
           and i.user_id = v_uid;

        if found then
          insert into public.trade_items (trade_id, item_id, offered_by_user_id)
          values (v_trade_id, v_offered_id, v_uid);
        end if;
      end if;
    end loop;
  end if;

  return v_trade_id;
end;
$$;

revoke all on function public.propose_trade(uuid, uuid[], text, timestamptz, numeric) from public, anon;
grant execute on function public.propose_trade(uuid, uuid[], text, timestamptz, numeric) to authenticated;

create or replace function public.respond_to_trade(
  p_trade  uuid,
  p_action text,
  p_reason text default null
)
returns void
language plpgsql
security definer
set search_path = ''
as $$
declare
  v_uid   uuid := auth.uid();
  v_trade public.trades;
  v_act   text := upper(trim(coalesce(p_action, '')));
  v_loc   text;
begin
  if v_uid is null then
    raise exception 'Not authenticated' using errcode = '28000';
  end if;

  select * into v_trade
    from public.trades
   where id = p_trade
   for update;

  if not found then
    raise exception 'Trade proposal not found';
  end if;

  if v_act = 'ACCEPT' then
    if v_trade.receiver_id <> v_uid and not public.is_admin() then
      raise exception 'Only the listing owner can accept this proposal';
    end if;

    if upper(coalesce(v_trade.status, '')) <> 'PENDING' then
      raise exception 'Only pending offers can be accepted';
    end if;

    update public.trades
       set status = 'ACCEPTED',
           updated_at = now()
     where id = p_trade;

    -- Reserve the requested item(s) so they leave the AVAILABLE marketplace
    update public.items
       set status = 'RESERVED',
           updated_at = now()
     where id in (
       select ti.item_id
         from public.trade_items ti
        where ti.trade_id = p_trade
          and ti.offered_by_user_id = v_trade.receiver_id
     );

    -- Auto-decline every other PENDING offer on those item(s)
    update public.trades other_t
       set status = 'DECLINED',
           updated_at = now()
     where other_t.id <> p_trade
       and upper(coalesce(other_t.status, '')) = 'PENDING'
       and exists (
         select 1
           from public.trade_items target_ti
           join public.trade_items other_ti
             on other_ti.item_id = target_ti.item_id
            and other_ti.offered_by_user_id = v_trade.receiver_id
          where target_ti.trade_id = p_trade
            and target_ti.offered_by_user_id = v_trade.receiver_id
            and other_ti.trade_id = other_t.id
       );

  elsif v_act = 'DECLINE' then
    if v_trade.receiver_id <> v_uid and not public.is_admin() then
      raise exception 'Only the listing owner can decline this proposal';
    end if;

    -- The decline reason is stored at the end of meetup_location as "[Reason: ...]"
    v_loc := regexp_replace(coalesce(v_trade.meetup_location, ''), '\s*\[Reason:\s*.+?\]\s*$', '', 'g');
    if p_reason is not null and btrim(p_reason) <> '' then
      v_loc := btrim(v_loc || ' [Reason: ' || btrim(p_reason) || ']');
    end if;

    update public.trades
       set status = 'DECLINED',
           meetup_location = v_loc,
           updated_at = now()
     where id = p_trade;

  elsif v_act = 'CANCEL' then
    if v_trade.proposer_id <> v_uid and v_trade.receiver_id <> v_uid and not public.is_admin() then
      raise exception 'Not authorized to cancel this trade';
    end if;

    update public.trades
       set status = 'CANCELLED',
           updated_at = now()
     where id = p_trade;

    -- Only an ACCEPTED trade holds a reservation. Cancelling a declined or
    -- pending one must not release an item reserved for a different trade.
    if upper(coalesce(v_trade.status, '')) = 'ACCEPTED' then
      update public.items
         set status = 'AVAILABLE',
             updated_at = now()
       where id in (
         select ti.item_id
           from public.trade_items ti
          where ti.trade_id = p_trade
            and ti.offered_by_user_id = v_trade.receiver_id
       )
       and upper(coalesce(status, '')) = 'RESERVED';
    end if;

  elsif v_act = 'COMPLETE' then
    if v_trade.receiver_id <> v_uid and v_trade.proposer_id <> v_uid and not public.is_admin() then
      raise exception 'Not authorized to complete this trade';
    end if;

    update public.trades
       set status = 'COMPLETED',
           updated_at = now()
     where id = p_trade;

    update public.items
       set status = 'TRADED',
           updated_at = now()
     where id in (
       select ti.item_id
         from public.trade_items ti
        where ti.trade_id = p_trade
     );

  else
    raise exception 'Unsupported trade action: %', p_action;
  end if;
end;
$$;

revoke all on function public.respond_to_trade(uuid, text, text) from public, anon;
grant execute on function public.respond_to_trade(uuid, text, text) to authenticated;

-- Admin: remove an item from the Marketplace without deleting it from the owner's Portfolio
create or replace function public.admin_delist_item(p_item uuid)
returns void
language plpgsql
security definer
set search_path = ''
as $$
begin
  if not public.is_admin() then
    raise exception 'Only admins can delist marketplace items' using errcode = '42501';
  end if;

  update public.items
     set status = 'DRAFT',
         updated_at = now()
   where id = p_item;

  if not found then
    raise exception 'Item not found';
  end if;
end;
$$;

revoke all on function public.admin_delist_item(uuid) from public, anon;
grant execute on function public.admin_delist_item(uuid) to authenticated;

-- Delete declined / cancelled offers 30 minutes after they were created
create or replace function public.cleanup_expired_declined_trades()
returns void
language plpgsql
security definer
set search_path = ''
as $$
begin
  delete from public.trades
   where status in ('DECLINED', 'CANCELLED')
     and created_at < (now() - interval '30 minutes');
end;
$$;

revoke all on function public.cleanup_expired_declined_trades() from public, anon;
grant execute on function public.cleanup_expired_declined_trades() to authenticated;

-- ---------------------------------------------------------------------
-- 10. Storage policies for the item-images bucket
-- ---------------------------------------------------------------------
create policy item_images_read on storage.objects
  for select to public using (bucket_id = 'item-images');

create policy item_images_insert_avatar on storage.objects
  for insert to authenticated
  with check (bucket_id = 'item-images'
              and (storage.foldername(name))[1] = 'avatars'
              and (storage.foldername(name))[2] = auth.uid()::text);

create policy item_images_insert_items on storage.objects
  for insert to authenticated
  with check (bucket_id = 'item-images'
              and (storage.foldername(name))[1] = 'items'
              and (storage.foldername(name))[2] = auth.uid()::text);

create policy item_images_update_own on storage.objects
  for update to authenticated
  using (bucket_id = 'item-images' and (storage.foldername(name))[2] = auth.uid()::text)
  with check (bucket_id = 'item-images' and (storage.foldername(name))[2] = auth.uid()::text);

create policy item_images_delete_own on storage.objects
  for delete to authenticated
  using (bucket_id = 'item-images' and (storage.foldername(name))[2] = auth.uid()::text);

create policy item_images_admin_delete on storage.objects
  for delete to authenticated
  using (bucket_id = 'item-images' and public.is_admin());

-- Make the API pick up the new schema
notify pgrst, 'reload schema';

commit;