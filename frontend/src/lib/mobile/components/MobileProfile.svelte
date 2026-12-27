<script lang="ts">
  import { recommendationLabel } from '../../ui/image-recommendations.ts';
  import { onMount, tick, type Snippet } from 'svelte';
  import { MediaQuery } from 'svelte/reactivity';
  import type { components } from '../../api/schema';
  import type { FavoriteTeam, MobilePlayerOption, MobilePlayerOptionsStatus, MobileProfileUpdate } from '../controller.ts';
  import { AVATAR_FILE_TYPES, avatarFileError } from '../controller.ts';
  import { ROLE_NAMES, TAB_NAMES, isMobileRole, type MobileRole } from '../navigation.ts';
  import MobileProfileCover from './MobileProfileCover.svelte';
  import MobileIcon from './MobileIcon.svelte';
  import './mobile-theme.css';

  interface Props {
    user: components['schemas']['MobileUserDto'];
    busy?: boolean;
    error?: string | null;
    playerOptions?: readonly MobilePlayerOption[];
    playerOptionsStatus?: MobilePlayerOptionsStatus;
    playerOptionsError?: string | null;
    onSaveFavoriteTeam: (value: FavoriteTeam) => boolean | Promise<boolean>;
    onSaveProfile: (changes: MobileProfileUpdate) => boolean | Promise<boolean>;
    onUploadAvatar: (file: File) => boolean | Promise<boolean>;
    onLoadPlayerOptions: () => boolean | Promise<boolean>;
    onLogout: () => void;
    awards?: Snippet;
    focusAward?: string | null;
    showNotificationPreferences?: boolean;
    clubName?: string;
    clubLogoUrl?: string | null;
    onOpenMore?: () => void;
    onOpenFamily?: () => void;
    onSwitchRole?: (role: MobileRole) => void | Promise<void>;
  }

  let { user, busy = false, error = null, playerOptions = [], playerOptionsStatus = 'idle', playerOptionsError = null,
    onSaveFavoriteTeam, onSaveProfile, onUploadAvatar, onLoadPlayerOptions, onLogout, onSwitchRole, onOpenMore, onOpenFamily, awards, focusAward = null, showNotificationPreferences = false, clubName = 'ΛΕΥΤΕΡΙΑ FC', clubLogoUrl = null }: Props = $props();
  const id = $props.id();
  const wideProfile = new MediaQuery('(min-width: 730px)');
  let awardsOpen = $state(false);
  $effect(() => {
    void user.id;
    void user.role;
    const code = focusAward;
    awardsOpen = wideProfile.current || !!code;
  });
  let draft = $state('');
  let submitting = $state(false);
  let saved = $state(false);
  let avatarFailed = $state(false);
  let editor = $state<'details' | 'notifications' | 'avatar' | 'player' | null>(null);
  let profileSaved = $state(false);
  let details = $state({ firstName: '', lastName: '', birthday: '', email: '' });
  let notificationDraft = $state<Record<string, boolean>>({});
  let firstNameInput = $state<HTMLInputElement>();
  let notificationHeading = $state<HTMLHeadingElement>();
  let profileHeading = $state<HTMLHeadingElement>();
  let detailsTrigger = $state<HTMLButtonElement>();
  let notificationsTrigger = $state<HTMLButtonElement>();
  let avatarTrigger = $state<HTMLButtonElement>();
  let avatarInput = $state<HTMLInputElement>();
  let selectedAvatar = $state<File | null>(null);
  let avatarPreview = $state<string | null>(null);
  let avatarSelectionError = $state<string | null>(null);
  let avatarPreviewFailed = $state(false);
  let avatarSaved = $state(false);
  let playerTrigger = $state<HTMLButtonElement>();
  let playerSelect = $state<HTMLSelectElement>();
  let playerDraft = $state('');
  let playerSaved = $state(false);
  let playerImageFailed = $state(false);
  // Keys/defaults come from pinned notification_center.py and GameHub.jsx.
  const notificationGroups = [
    { label: 'Λευτεριά FC', options: [
      { key: 'events', label: 'Εκδηλώσεις' }, { key: 'training', label: 'Προπονήσεις' },
      { key: 'match_reminders', label: 'Υπενθυμίσεις αγώνων' }, { key: 'messages', label: 'Μηνύματα' },
      { key: 'news', label: 'Νέα' }, { key: 'administrative', label: 'Ενημερώσεις συλλόγου' },
      { key: 'goals_live', label: 'Ζωντανές ενημερώσεις γκολ' }, { key: 'reels', label: 'Στιγμές' },
      { key: 'shop_offers', label: 'Προσφορές καταστήματος' }
    ] },
    { label: 'Κοινότητα', options: [
      { key: 'social', label: 'Ενημερώσεις κοινότητας' }, { key: 'social_comments', label: 'Σχόλια' },
      { key: 'social_reactions', label: 'Αντιδράσεις' }, { key: 'social_mentions', label: 'Αναφορές στο όνομά μου' },
      { key: 'social_follows', label: 'Ακολουθήσεις' }, { key: 'social_friendships', label: 'Αιτήματα φιλίας' },
      { key: 'social_messages', label: 'Μηνύματα κοινότητας' }, { key: 'social_moderation', label: 'Ενημερώσεις εποπτείας' },
      { key: 'social_communities', label: 'Ομάδες κοινότητας' }
    ] },
    { label: 'Παιχνίδια', options: [{ key: 'game_hub_giveaways', label: 'Διαγωνισμοί Game Hub' }] }
  ] as const;
  const identityId = $derived(user.id);
  const activeRole = $derived(isMobileRole(user.role) ? user.role : null);
  const accountRoles = $derived(user.current_role_available && activeRole ?
    [...new Set((user.available_roles ?? []).filter(isMobileRole))].filter(role => role !== activeRole) : []);
  const savedPreference = $derived(user.favorite_team ?? null);
  const savedPlayerId = $derived(user.favourite_player_id ?? '');
  const storedPlayerUnlisted = $derived(savedPlayerId !== '' && !playerOptions.some((player) => player.id === savedPlayerId));
  const selectedPlayer = $derived(playerOptions.find((player) => player.id === playerDraft));
  const playerChanged = $derived(playerDraft !== savedPlayerId);
  const playerChoiceValid = $derived(playerDraft === '' || playerDraft === savedPlayerId ||
    (playerOptionsStatus === 'ready' && playerOptions.some((player) => player.id === playerDraft)));
  const avatar = $derived(user.avatar_url);
  const initial = $derived(user.name.trim().slice(0, 1).toLocaleUpperCase('el-GR') || '?');
  const isBusy = $derived(busy || submitting);
  const unknownPreference = $derived(savedPreference !== null && savedPreference !== 'first_team' && savedPreference !== 'academy' && savedPreference !== 'both');
  const changed = $derived((draft === '' ? null : draft) !== savedPreference);
  const updatedAt = $derived(user.updated_at && !Number.isNaN(Date.parse(user.updated_at))
    ? new Intl.DateTimeFormat('el-GR', { dateStyle: 'medium', timeStyle: 'short' }).format(new Date(user.updated_at)) : null);
  const notificationChanged = $derived(notificationGroups.some((group) => group.options.some((option) =>
    notificationDraft[option.key] !== (user.notification_prefs?.[option.key] ?? option.key !== 'game_hub_giveaways'))));

  $effect(() => {
    void identityId;
    draft = savedPreference === 'first_team' || savedPreference === 'academy' || savedPreference === 'both' ? savedPreference : '';
    saved = false;
  });
  $effect(() => { void avatar; avatarFailed = false; });
  $effect(() => { void identityId; void user.role; editor = null; profileSaved = false; selectedAvatar = null; avatarSaved = false; avatarSelectionError = null; playerSaved = false; });
  $effect(() => { void selectedPlayer?.image_url; playerImageFailed = false; });
  $effect(() => {
    if (editor === 'player' && playerOptionsStatus !== 'loading') void tick().then(() => playerSelect?.focus());
  });
  $effect(() => {
    const file = selectedAvatar;
    if (!file) { avatarPreview = null; return; }
    const preview = URL.createObjectURL(file);
    avatarPreview = preview;
    return () => URL.revokeObjectURL(preview);
  });

  export function openAvatar() {
    if(isBusy||editor!==null){
      profileHeading?.focus();
      return;
    }
    selectedAvatar = null;
    avatarSelectionError = null;
    avatarPreviewFailed = false;
    avatarSaved = false;
    editor = 'avatar';
    void tick().then(() => avatarInput?.focus());
  }

  function chooseAvatar(event: Event) {
    const input = event.currentTarget as HTMLInputElement;
    const file = input.files?.[0];
    if (isBusy || !file) return;
    const validation = avatarFileError(file);
    selectedAvatar = validation ? null : file;
    avatarSelectionError = validation;
    avatarPreviewFailed = false;
    avatarSaved = false;
    input.value = '';
  }

  async function uploadAvatar(event: SubmitEvent) {
    event.preventDefault();
    if (isBusy || !selectedAvatar || avatarPreviewFailed) return;
    submitting = true;
    avatarSaved = false;
    profileSaved = false;
    saved = false;
    try {
      if (await onUploadAvatar(selectedAvatar)) {
        selectedAvatar = null;
        editor = null;
        avatarSaved = true;
        void tick().then(() => profileHeading?.focus());
      }
    } finally { submitting = false; }
  }

  function openDetails() {
    details = { firstName: user.first_name ?? '', lastName: user.last_name ?? '', birthday: user.birthday ?? '', email: user.email ?? '' };
    profileSaved = false;
    editor = 'details';
    void tick().then(() => firstNameInput?.focus());
  }

  function openPlayer() {
    if (user.role !== 'fan') return;
    playerDraft = savedPlayerId;
    playerSaved = false;
    editor = 'player';
    void onLoadPlayerOptions();
  }

  async function savePlayer(event: SubmitEvent) {
    event.preventDefault();
    if (isBusy || !playerChanged || !playerChoiceValid || playerOptionsStatus === 'loading') return;
    submitting = true;
    playerSaved = false;
    profileSaved = false;
    saved = false;
    try {
      if (await onSaveProfile({ favourite_player_id: playerDraft })) {
        editor = null;
        playerSaved = true;
        void tick().then(() => profileHeading?.focus());
      }
    } finally { submitting = false; }
  }

  function openNotifications() {
    notificationDraft = Object.fromEntries(Object.entries(user.notification_prefs ?? {}).filter(([, value]) => typeof value === 'boolean'));
    for (const group of notificationGroups) for (const option of group.options) {
      notificationDraft[option.key] = user.notification_prefs?.[option.key] ?? option.key !== 'game_hub_giveaways';
    }
    profileSaved = false;
    editor = 'notifications';
    void tick().then(() => notificationHeading?.focus());
  }
  onMount(() => {
    if (showNotificationPreferences && user.current_role_available) openNotifications();
  });

  function showEditor(dialog: HTMLDialogElement) {
    dialog.showModal();
  }

  function cancelEditor() {
    if (isBusy) return;
    const previous = editor;
    selectedAvatar = null;
    avatarSelectionError = null;
    avatarPreviewFailed = false;
    editor = null;
    void tick().then(() => (previous === 'details' ? detailsTrigger : previous === 'avatar' ? avatarTrigger : previous === 'player' ? playerTrigger : notificationsTrigger)?.focus());
  }

  async function saveProfile(event: SubmitEvent) {
    event.preventDefault();
    if (isBusy) return;
    const changes: MobileProfileUpdate = editor === 'details' ? {
      first_name: details.firstName.trim(), last_name: details.lastName.trim(), birthday: details.birthday,
      email: details.email.trim()
    } : { notification_prefs: { ...notificationDraft } };
    submitting = true;
    profileSaved = false;
    saved = false;
    try {
      if (await onSaveProfile(changes)) {
        editor = null;
        profileSaved = true;
        void tick().then(() => profileHeading?.focus());
      }
    } finally { submitting = false; }
  }

  async function save(event: SubmitEvent) {
    event.preventDefault();
    if (isBusy || !changed) return;
    const selection = draft === 'first_team' || draft === 'academy' || draft === 'both' ? draft : null;
    saved = false;
    submitting = true;
    try { saved = await onSaveFavoriteTeam(selection); }
    finally { submitting = false; }
  }
</script>

{#snippet menuArrow()}
  <svg class="menu-arrow" width="16" height="16" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round" aria-hidden="true"><path d="m9 18 6-6-6-6"/></svg>
{/snippet}

{#snippet infoIcon()}
  <svg aria-hidden="true" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round"><circle cx="12" cy="12" r="10"/><path d="M12 16v-4m0-4h.01"/></svg>
{/snippet}

<section class="lf-mobile-theme profile" aria-labelledby={`${id}-title`} aria-busy={isBusy} data-testid="mobile-own-profile">
  <div class="identity-card">
    {#if activeRole==='fan' && user.current_role_available}
      <h2 class="account-heading">Ο λογαριασμός μου</h2>
    {:else}
      <MobileProfileCover {clubName} {clubLogoUrl} player={activeRole === 'player'}/>
    {/if}
  <header class="profile-heading">
    <div class="photo">
      <div class="avatar" aria-hidden="true">
        {#if avatar && !avatarFailed}<img src={avatar} alt="" onerror={() => { avatarFailed = true; }} />{:else}<span>{initial}</span>{/if}
      </div>
      <button bind:this={avatarTrigger} class="camera" type="button" disabled={isBusy || editor !== null}
        onclick={openAvatar} aria-label="Αλλαγή φωτογραφίας προφίλ" data-testid="profile-edit-avatar">
        <svg aria-hidden="true" width="14" height="14" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round">
          <path d="M14.5 4h-5L7 7H4a2 2 0 0 0-2 2v9a2 2 0 0 0 2 2h16a2 2 0 0 0 2-2V9a2 2 0 0 0-2-2h-3l-2.5-3z"/><circle cx="12" cy="13" r="3"/>
        </svg>
      </button>
    </div>
    <div class="profile-name">
      <h1 bind:this={profileHeading} tabindex="-1" id={`${id}-title`}>{user.name}</h1>
      {#if activeRole}<p class="role" data-testid="profile-active-role">{activeRole === 'parent' ? 'Γονέας / Κηδεμόνας' : ROLE_NAMES[activeRole]}</p>{/if}
      {#if user.email}<p class="email">{user.email}</p>{/if}
    </div>
    <button bind:this={detailsTrigger} class="edit" type="button" disabled={isBusy || editor !== null} onclick={openDetails} data-testid="profile-edit-details">Επεξεργασία</button>
  </header>
    {#if activeRole==='player'&&user.current_role_available}
      <nav class="player-paths" aria-label="Το ποδόσφαιρό μου">
        <a href="/app?tab=team">Η ομάδα μου</a>
        <a href="/app?tab=calendar">Πρόγραμμα</a>
        <a href="/app?tab=traininghub">Εκπαίδευση</a>
      </nav>
    {/if}
  </div>

  <div class="profile-settings">
  {#if error && !editor}<p class="feedback error" role="alert" data-testid="profile-error">{error}</p>{/if}
  {#if profileSaved}<p class="feedback success" role="status" data-testid="profile-saved">Οι αλλαγές σου αποθηκεύτηκαν.</p>{/if}
  {#if avatarSaved}<p class="feedback success" role="status" data-testid="avatar-saved">Η φωτογραφία προφίλ αποθηκεύτηκε.</p>{/if}
  {#if playerSaved}<p class="feedback success" role="status" data-testid="favorite-player-saved">Η προτίμηση παίκτη αποθηκεύτηκε.</p>{/if}

  {#if editor}
    <dialog use:showEditor class:full-editor={editor === 'details'}
      aria-labelledby={`${id}-${editor === 'details' ? 'edit' : editor}-title`}
      oncancel={event => { event.preventDefault(); cancelEditor(); }}>
      <button class="close-editor" type="button" disabled={isBusy} onclick={cancelEditor} aria-label="Κλείσιμο">×</button>
      {#if error}<p class="feedback error" role="alert" data-testid="profile-error">{error}</p>{/if}
  {#if editor === 'player' && user.role === 'fan'}
    <form class="profile-editor" onsubmit={savePlayer} aria-labelledby={`${id}-player-title`} aria-busy={playerOptionsStatus === 'loading' || isBusy} data-testid="favorite-player-form">
      <h2 id={`${id}-player-title`}>Αγαπημένος παίκτης</h2>
      <p class="hint" id={`${id}-player-help`}>Επίλεξε παίκτη από την πρώτη ομάδα ή αφαίρεσε την προτίμησή σου.</p>
      {#if playerOptionsStatus === 'idle'}<button type="button" class="secondary" disabled={isBusy} onclick={() => void onLoadPlayerOptions()} data-testid="favorite-player-load">Φόρτωση παικτών</button>{/if}
      {#if playerOptionsStatus === 'loading'}<p role="status" data-testid="favorite-player-loading">Φόρτωση παικτών…</p>{/if}
      {#if playerOptionsStatus === 'error'}
        <p class="error" role="alert" data-testid="favorite-player-error">{playerOptionsError}</p>
        <button type="button" class="secondary" disabled={isBusy} onclick={() => void onLoadPlayerOptions()} data-testid="favorite-player-retry">Δοκιμή ξανά</button>
      {/if}
      {#if playerOptionsStatus === 'ready' && playerOptions.length === 0}<p role="status" data-testid="favorite-player-empty">Δεν υπάρχουν διαθέσιμοι παίκτες στην πρώτη ομάδα.</p>{/if}
      {#if storedPlayerUnlisted && playerOptionsStatus === 'ready'}<p class="hint" data-testid="favorite-player-unlisted">Η αποθηκευμένη επιλογή δεν υπάρχει στη διαθέσιμη λίστα. Διατηρείται μέχρι να επιλέξεις άλλον παίκτη ή «Κανένας».</p>{/if}
      <label for={`${id}-favorite-player`}>Προτίμηση παίκτη</label>
      <select bind:this={playerSelect} id={`${id}-favorite-player`} bind:value={playerDraft} disabled={isBusy || playerOptionsStatus === 'loading'}
        aria-describedby={`${id}-player-help`} data-testid="favorite-player-select">
        <option value="">Κανένας</option>
        {#if storedPlayerUnlisted}<option value={savedPlayerId}>{playerOptionsStatus === 'ready' ? 'Αποθηκευμένη επιλογή (εκτός λίστας)' : 'Αποθηκευμένη επιλογή'}</option>{/if}
        {#if playerOptionsStatus === 'ready'}
          {#each playerOptions as player (player.id)}<option value={player.id}>#{player.number} · {player.name}{player.position ? ` · ${player.position}` : ''}</option>{/each}
        {/if}
      </select>
      {#if selectedPlayer && playerOptionsStatus === 'ready'}
        <div class="player-preview" data-testid="favorite-player-preview">
          {#if selectedPlayer.image_url && !playerImageFailed}<img src={selectedPlayer.image_url} alt="" onerror={() => { playerImageFailed = true; }} />{/if}
          <p><strong>{selectedPlayer.name}</strong><span>#{selectedPlayer.number}{selectedPlayer.position ? ` · ${selectedPlayer.position}` : ''}</span></p>
        </div>
      {/if}
      <div class="form-actions">
        <button type="button" class="secondary" disabled={isBusy} onclick={cancelEditor} data-testid="favorite-player-cancel">Ακύρωση</button>
        <button type="submit" class="primary" disabled={isBusy || !playerChanged || !playerChoiceValid || playerOptionsStatus === 'loading'} data-testid="favorite-player-save">{isBusy ? 'Αποθήκευση…' : 'Αποθήκευση'}</button>
      </div>
    </form>
  {:else if editor === 'avatar'}
    <form class="profile-editor" onsubmit={uploadAvatar} aria-labelledby={`${id}-avatar-title`} data-testid="profile-avatar-form">
      <h2 id={`${id}-avatar-title`}>Αλλαγή φωτογραφίας</h2>
      <label for={`${id}-avatar-file`}>Νέα φωτογραφία προφίλ</label>
      <input bind:this={avatarInput} id={`${id}-avatar-file`} type="file" accept={AVATAR_FILE_TYPES.join(',')}
        disabled={isBusy} onchange={chooseAvatar} aria-describedby={`${id}-avatar-help`} data-testid="avatar-file-input" />
      <p class="hint" id={`${id}-avatar-help`}>Προτεινόμενη ανάλυση: {recommendationLabel('avatar')} (ενδεικτικά). Πρόσωπο στο κέντρο. JPEG, PNG, WebP ή GIF, έως 5 MB. Η φωτογραφία προφίλ έχει δημόσιο σύνδεσμο. Τα κινούμενα αρχεία αποθηκεύονται ως στατική φωτογραφία.</p>
      {#if avatarSelectionError}<p class="error" role="alert" data-testid="avatar-selection-error">{avatarSelectionError}</p>{/if}
      {#if selectedAvatar && avatarPreview}
        <figure class="avatar-preview" data-testid="avatar-preview">
          <img src={avatarPreview} alt="Προεπισκόπηση της νέας φωτογραφίας" onerror={() => { avatarPreviewFailed = true; }} />
          <figcaption>{selectedAvatar.name}</figcaption>
        </figure>
      {/if}
      {#if avatarPreviewFailed}<p class="error" role="alert">Δεν ήταν δυνατή η προεπισκόπηση. Επίλεξε άλλη φωτογραφία.</p>{/if}
      <div class="form-actions">
        <button type="button" class="secondary" disabled={isBusy} onclick={cancelEditor} data-testid="avatar-cancel">Ακύρωση</button>
        <button type="submit" class="primary" disabled={isBusy || !selectedAvatar || avatarPreviewFailed} data-testid="avatar-upload">{isBusy ? 'Μεταφόρτωση…' : 'Αποθήκευση φωτογραφίας'}</button>
      </div>
    </form>
  {:else if editor === 'details'}
    <form class="profile-editor" onsubmit={saveProfile} aria-labelledby={`${id}-edit-title`} data-testid="profile-details-form">
      <h2 id={`${id}-edit-title`}>Επεξεργασία προφίλ</h2>
      <fieldset disabled={isBusy}>
        <label for={`${id}-first-name`}>Όνομα</label>
        <input bind:this={firstNameInput} id={`${id}-first-name`} bind:value={details.firstName} autocomplete="given-name" maxlength="100" required data-testid="profile-first-name" />
        <label for={`${id}-last-name`}>Επώνυμο</label>
        <input id={`${id}-last-name`} bind:value={details.lastName} autocomplete="family-name" maxlength="100" required data-testid="profile-last-name" />
        <label for={`${id}-birthday`}>Ημερομηνία γέννησης</label>
        <input id={`${id}-birthday`} type="date" bind:value={details.birthday} autocomplete="bday" required data-testid="profile-birthday" />
        <label for={`${id}-email`}>Email <span class="optional">(προαιρετικό)</span></label>
        <input id={`${id}-email`} type="email" bind:value={details.email} autocomplete="email" maxlength="254" data-testid="profile-email" />
        <label for={`${id}-phone`}>Τηλέφωνο</label>
        <input id={`${id}-phone`} type="tel" value={user.phone} readonly aria-describedby={`${id}-phone-help`} data-testid="profile-phone-locked" />
        <p class="hint" id={`${id}-phone-help`}>Το τηλέφωνο σύνδεσης δεν αλλάζει από το προφίλ.</p>
        <div class="form-actions">
          <button type="button" class="secondary" onclick={cancelEditor} data-testid="profile-details-cancel">Ακύρωση</button>
          <button type="submit" class="primary" data-testid="profile-details-save">{isBusy ? 'Αποθήκευση…' : 'Αποθήκευση'}</button>
        </div>
      </fieldset>
    </form>
  {:else if editor === 'notifications'}
    <form class="profile-editor" onsubmit={saveProfile} aria-labelledby={`${id}-notifications-title`} data-testid="profile-notifications-form">
      <h2 bind:this={notificationHeading} tabindex="-1" id={`${id}-notifications-title`}>Προτιμήσεις ειδοποιήσεων</h2>
      <fieldset disabled={isBusy}>
        {#each notificationGroups as group (group.label)}
          <fieldset class="notification-group"><legend>{group.label}</legend>
            {#each group.options as option (option.key)}
              <label class="checkbox-row" for={`${id}-${option.key}`}>
                <span>{option.label}</span><input id={`${id}-${option.key}`} type="checkbox" bind:checked={notificationDraft[option.key]} data-testid={`notification-pref-${option.key}`} />
              </label>
            {/each}
          </fieldset>
        {/each}
        <div class="form-actions">
          <button type="button" class="secondary" onclick={cancelEditor} data-testid="profile-notifications-cancel">Ακύρωση</button>
          <button type="submit" class="primary" disabled={!notificationChanged} data-testid="profile-notifications-save">{isBusy ? 'Αποθήκευση…' : 'Αποθήκευση'}</button>
        </div>
      </fieldset>
    </form>
  {/if}
    </dialog>
  {:else}
    <div class="profile-actions">
      <h2>Ρυθμίσεις και πρόσβαση</h2>
      {#if onOpenFamily}<button type="button" disabled={isBusy} onclick={onOpenFamily} data-testid="profile-family">{@render infoIcon()}<span>Οικογενειακές ρυθμίσεις</span>{@render menuArrow()}</button>{/if}
      <button bind:this={notificationsTrigger} type="button" disabled={isBusy} onclick={openNotifications} data-testid="profile-edit-notifications"><MobileIcon name="bell" size={18}/><span>Ειδοποιήσεις</span>{@render menuArrow()}</button>
      {#if onOpenMore}<button type="button" disabled={isBusy} onclick={onOpenMore} data-testid="profile-more"><MobileIcon name="grid" size={18}/><span>{TAB_NAMES.more}</span>{@render menuArrow()}</button>{/if}
      {#if user.role === 'fan'}<button bind:this={playerTrigger} type="button" disabled={isBusy} onclick={openPlayer} data-testid="profile-edit-favorite-player"><MobileIcon name="user" size={18}/><span>Αγαπημένος παίκτης</span>{@render menuArrow()}</button>{/if}
    <details class="account-info">
      <summary>{@render infoIcon()}<span>Στοιχεία λογαριασμού</span>{@render menuArrow()}</summary>
      <dl class="identity-details">
        <div><dt>Τηλέφωνο</dt><dd>{user.phone}</dd></div>
        {#if user.birthday}<div><dt>Ημερομηνία γέννησης</dt><dd>{user.birthday}</dd></div>{/if}
        {#if updatedAt && user.updated_at}<div><dt>Τελευταία ενημέρωση</dt><dd><time datetime={user.updated_at}>{updatedAt}</time></dd></div>{/if}
      </dl>
    </details>
    </div>
  {/if}

  {#if user.role === 'fan'}
  <form class="preference-form" onsubmit={save} aria-labelledby={`${id}-preference-title`} data-testid="favorite-team-form">
    <h2 id={`${id}-preference-title`}>Η ομάδα που υποστηρίζω</h2>
    <p id={`${id}-preference-help`}>Διάλεξε την προτίμησή σου για την πρώτη ομάδα και την Ακαδημία.</p>
    {#if unknownPreference}<p class="hint">Η αποθηκευμένη επιλογή δεν είναι διαθέσιμη. Μπορείς να επιλέξεις νέα προτίμηση.</p>{/if}
    <label for={`${id}-favorite-team`}>Προτίμηση ομάδας</label>
    <select id={`${id}-favorite-team`} bind:value={draft} disabled={isBusy || editor !== null}
      onchange={() => { saved = false; }} aria-describedby={`${id}-preference-help`} data-testid="favorite-team-select">
      <option value="">Χωρίς προτίμηση</option>
      <option value="first_team">Πρώτη ομάδα</option>
      <option value="academy">Ακαδημία</option>
      <option value="both">Όλη η Λευτεριά</option>
    </select>
    {#if saved}<p class="success" role="status" data-testid="favorite-team-saved">Η προτίμησή σου αποθηκεύτηκε.</p>{/if}
    <button type="submit" class="primary" disabled={isBusy || !changed || editor !== null} data-testid="favorite-team-save">{isBusy ? 'Αποθήκευση…' : 'Αποθήκευση προτίμησης'}</button>
  </form>

  {/if}

  {#if onSwitchRole && accountRoles.length > 0 && editor === null}
    <section class="account-roles" aria-labelledby={`${id}-roles-title`} data-testid="profile-account-roles">
      <h2 id={`${id}-roles-title`}>Οι ρόλοι μου</h2>
      <p>Ένας αριθμός τηλεφώνου, ξεχωριστό προφίλ και δικαιώματα για κάθε ρόλο.</p>
      {#each accountRoles as target (target)}
        <button class="secondary" type="button" disabled={isBusy || (activeRole === 'fan' && changed)} onclick={() => void onSwitchRole?.(target)} data-testid={`profile-switch-role-${target}`}>Μετάβαση: {ROLE_NAMES[target]}</button>
      {/each}
      {#if activeRole === 'fan' && changed}<p role="status">Αποθήκευσε την προτίμηση ομάδας ή επανάφερε την επιλογή πριν αλλάξεις ρόλο.</p>{/if}
    </section>
  {/if}

  <button class="logout" type="button" disabled={isBusy} onclick={onLogout} data-testid="profile-logout"><svg aria-hidden="true" width="18" height="18" viewBox="0 0 24 24" fill="none" stroke="currentColor" stroke-width="2" stroke-linecap="round" stroke-linejoin="round"><path d="M10 17l5-5-5-5m5 5H3" transform="translate(6 0)"/><path d="M10 21H5a2 2 0 0 1-2-2V5a2 2 0 0 1 2-2h5"/></svg>Αποσύνδεση</button>
  </div>
  {#if awards}
    <details class="profile-awards" bind:open={awardsOpen}>
      <summary><MobileIcon name="trophy" size={18}/><span>Διακρίσεις και στατιστικά</span><MobileIcon name="chevron" size={16}/></summary>
      {@render awards()}
    </details>
  {/if}
</section>

<style>
  .profile { display:grid; gap:16px; min-width:0; margin-inline:auto; }
  .profile-awards { grid-column:1/-1; min-width:0; }
  .profile-awards summary { display:flex; align-items:center; gap:12px; min-height:49px; padding:12px 16px; border:1px solid #1e1e1e; border-radius:12px; color:#a1a1aa; background:#121212; cursor:pointer; list-style:none; }
  .profile-awards summary::-webkit-details-marker { display:none; }
  .profile-awards summary:focus-visible { outline:2px solid var(--lf-accent); outline-offset:2px; }
  .profile-awards summary span { flex:1; font:400 14px/20px var(--lf-body); color:#fff; }
  .profile-awards[open] summary :global(svg:last-child) { transform:rotate(180deg); }
  .profile-actions,.account-info,.profile-editor,.preference-form,.account-roles {
    min-width:0; border:1px solid #1e1e1e; border-radius:16px; background:#121212;
  }
  .profile-heading { display:grid; grid-template-columns:auto minmax(0,1fr); align-items:center; gap:16px; padding:16px; border-color:var(--lf-line); }
  .profile-name { flex:1; min-width:0; }
  .profile-name h1 { margin:0; font:700 var(--lf-workspace-title)/1.2 var(--lf-heading); overflow-wrap:anywhere; }
  .profile-name p { margin:4px 0 0; font-size:15px; line-height:1.4; overflow-wrap:anywhere; }
  .role { color:var(--lf-accent); font-family:var(--lf-heading); font-weight:600; }
  .email { color:var(--lf-muted); }
  .photo { position:relative; flex:none; }
  .avatar { display:grid; place-items:center; width:72px; height:72px; overflow:hidden; border:2px solid var(--lf-accent); border-radius:50%; background:#1a1a1a; color:var(--lf-accent); font-size:16px; font-weight:700; }
  .avatar img { width:100%; height:100%; object-fit:cover; }
  .photo .camera { position:absolute; bottom:-7px; right:-8px; display:grid; place-items:center;
    width:44px; height:44px; min-height:44px; padding:0; border:0; border-radius:50%;
    background:transparent; color:var(--lf-on-accent); }
  .camera::before { content:''; position:absolute; inset:5px; background:var(--lf-accent); border-radius:50%; }
  .camera svg { position:relative; }
  .profile-heading .edit { grid-column:1/-1; min-height:44px; padding:0 12px; border:1px solid var(--lf-brand-edge); border-radius:var(--lf-radius); background:var(--lf-accent-wash); color:var(--lf-accent); font-size:16px; font-weight:600; }
  .profile-settings { min-width:0; display:grid; gap:16px; }
  .account-info summary { cursor:pointer; list-style:none; }
  .account-info summary::-webkit-details-marker { display:none; }
  .account-info summary:focus-visible { outline:2px solid var(--lf-accent); outline-offset:2px; }
  .profile-actions { overflow:hidden; }
  .profile-actions h2 {margin:0;padding:16px;border-inline-start:3px solid var(--lf-accent);border-bottom:1px solid var(--lf-line);font:700 var(--lf-workspace-section)/1.2 var(--lf-heading)}
  .profile-actions :is(button,summary):hover {background:var(--lf-elevated)}
  .profile-actions :is(button,summary) :global(svg:first-child) {color:var(--lf-accent)}
  .profile-actions button,.account-info summary { display:flex; align-items:center; gap:12px; min-height:48px; padding:14px 16px; border:0; border-bottom:1px solid #1e1e1e; border-radius:0; background:transparent; color:#a1a1aa; font-size:14px; line-height:20px; text-align:start; }
  .profile-actions button:focus-visible { outline-offset:-2px; }
  .profile-actions button span,.account-info summary span { flex:1; color:#fff; }
  .menu-arrow { flex:none; color:var(--lf-muted); }
  .profile-editor,.preference-form,.account-roles { padding:16px; }
  dialog { position:fixed; inset:0; width:min(calc(100% - 32px),448px); max-width:none; max-height:85dvh; margin:auto; padding:16px; color:#fff; background:#101010; border:1px solid #292929; border-radius:16px; overflow-y:auto; overscroll-behavior:contain; }
  dialog::backdrop { background:#000b; }
  dialog.full-editor { inset:0 0 0 auto; width:min(100%,576px); height:100dvh; max-height:none; margin:0; padding:calc(16px + env(safe-area-inset-top,0px)) 16px calc(24px + env(safe-area-inset-bottom,0px)); border-radius:0; }
  dialog .profile-editor { border:0; background:transparent; padding:0; }
  dialog .profile-editor h2 { min-height:44px; display:flex; align-items:center; }
  dialog .close-editor { float:right; position:relative; width:44px; height:44px; min-height:0; padding:0; border:0; border-radius:50%; background:transparent; color:#d4d4d8; font-size:24px; }
  .account-info { border:0; border-radius:0; }
  .account-info summary { border-bottom:0; }
  .account-info[open] summary .menu-arrow { transform:rotate(90deg); }
  .identity-card { min-width:0; border:1px solid var(--lf-line); border-radius:12px;
    background:var(--lf-surface); overflow:hidden; container-type:inline-size; }
  @container (max-width:380px) {
    .profile-heading { display:grid; grid-template-columns:auto minmax(0,1fr); gap:10px 16px; }
    .profile-heading .photo { grid-row:1/3; align-self:start; }
    .profile-heading .edit { grid-column:2; justify-self:start; }
  }
  .avatar-preview { margin:18px 0 0; }
  .avatar-preview img { display:block; width:160px; height:160px; max-width:100%; margin:0 auto; border:1px solid var(--lf-brand-edge); border-radius:8px; object-fit:contain; background:var(--lf-bg); }
  .avatar-preview figcaption { margin-top:8px; color:var(--lf-muted); font-size:12px; text-align:center; overflow-wrap:anywhere; }
  .player-preview { display:flex; align-items:center; gap:12px; margin-top:16px; }
  .player-preview img { width:54px; height:54px; border-radius:6px; object-fit:cover; }
  .player-preview p { margin:0; overflow-wrap:anywhere; }
  .player-preview strong,.player-preview span { display:block; }
  .player-preview span { margin-top:4px; color:var(--lf-muted); font-size:12px; }
  .identity-details { margin:0; padding:10px clamp(16px,3vw,30px) 20px; }
  .identity-details > div { padding:11px 0; border-bottom:1px solid var(--lf-line); }
  .identity-details > div:last-child { padding-bottom:0; border-bottom:0; }
  dt { color:var(--lf-muted); font-size:12px; }
  dd { margin:4px 0 0; color:var(--lf-text); overflow-wrap:anywhere; }
  h2 { margin:0 0 8px; font-size:16px; line-height:1.2; }
  form > p { margin:0 0 16px; color:var(--lf-muted); font-size:12px; line-height:1.5; }
  form .hint { color:#e0c58d; }
  label { display:block; margin:15px 0 7px; color:var(--lf-muted); font-size:13px; }
  input,select { width:100%; min-height:48px; padding:11px 12px; border:1px solid var(--lf-line); border-radius:6px; background:var(--lf-surface); color:#fff; }
  input[readonly] { color:var(--lf-muted); }
  fieldset { min-width:0; padding:0; margin:0; border:0; }
  .form-actions { display:grid; grid-template-columns:1fr 1fr; gap:10px; margin-top:20px; }
  .form-actions .primary { margin-top:0; }
  .secondary { border:1px solid var(--lf-line); background:var(--lf-surface); color:var(--lf-gold-light); }
  .optional,.hint { color:var(--lf-muted); font-size:11px; }
  .hint { margin:8px 0 0; }
  .notification-group { margin-top:19px; }
  legend { padding:0 0 6px; color:var(--lf-gold-light); font-family:var(--lf-heading); font-size:18px; }
  .checkbox-row { display:flex; align-items:center; justify-content:space-between; gap:15px; min-height:46px; margin:0; padding:10px 0; border-bottom:1px solid var(--lf-line); cursor:pointer; }
  .checkbox-row input { flex:0 0 auto; width:19px; height:19px; min-height:0; margin:0; accent-color:var(--lf-gold); }
  .feedback { margin:0 0 16px; font-size:13px; }
  button { width:100%; min-height:46px; padding:11px 14px; border-radius:6px; cursor:pointer; }
  .primary { margin-top:16px; border:1px solid var(--lf-gold); background:linear-gradient(110deg,var(--lf-accent-bright),var(--lf-accent)); color:var(--lf-on-accent); font-weight:600; }
  .primary:hover:not(:disabled) { background:var(--lf-gold-light); }
  .primary:disabled { cursor:default; }
  .error { padding:11px; border:1px solid #ef444455; border-radius:6px; background:#ef444411; color:#fca5a5; font-size:13px; overflow-wrap:anywhere; }
  .success { color:#a4deb2; font-size:13px; }
  form .success { margin:13px 0 0; }
  .account-roles { display:grid; gap:9px; }
  .account-roles p { color:var(--lf-muted); font-size:12px; line-height:1.5; margin:0 0 5px; }
  .account-roles button { text-align:start; font-family:var(--lf-heading); font-weight:600; }
  .logout { display:flex; align-items:center; justify-content:center; gap:8px; margin-top:8px; border:1px solid #ef444433; border-radius:16px; background:#ef44441a; color:#f87171; font-size:14px; font-weight:500; }
  @media(max-width:1023px) {
    .profile-actions,.logout { border-radius:12px; }
    .profile-name h1 { font-weight:700; }
    .profile-name .role,.profile-name .email { line-height:1.45; }
    .profile-heading .edit { line-height:1.2; border-radius:var(--lf-radius); }
    .logout { min-height:49.5px; font-size:13px; line-height:19.5px; }
  }
  @media(min-width:730px) and (max-width:1023px), (min-width:1190px) {
    .profile { grid-template-columns:minmax(260px,.8fr) minmax(0,1.2fr); align-items:start; }
  }
  .profile :is(.profile-heading,.profile-actions,.profile-awards summary,.logout,.account-roles,.preference-form) {border-radius:var(--lf-radius);border-color:var(--lf-line)}
  .profile :is(.profile-actions button,.account-info summary,.profile-awards summary span,.logout) {font-size:16px;line-height:1.35}
  .profile :is(.account-roles p,form>p,.hint,.optional,label,dt) {font-size:14px;line-height:1.5}
  .profile .account-info summary:focus-visible {outline-offset:-3px}
  .profile :is(.profile-editor,.preference-form,.account-roles) h2 {font:700 var(--lf-workspace-section)/1.3 var(--lf-heading)}
  .profile :is(input,select) {font-size:16px}
  .profile .form-actions {grid-template-columns:repeat(auto-fit,minmax(min(150px,100%),1fr))}
  .notification-group .checkbox-row:has(:checked) {color:var(--lf-text)}
  .notification-group .checkbox-row:focus-within {background:var(--lf-elevated)}
  .account-heading{margin:0;padding:16px 16px 0;font:700 var(--lf-workspace-section)/1 var(--lf-heading);color:var(--lf-accent)}
  .player-paths{display:grid;grid-template-columns:repeat(3,minmax(0,1fr));gap:1px;background:var(--lf-line);border-top:1px solid var(--lf-line)}
  .player-paths a{display:grid;place-items:center;min-height:48px;color:var(--lf-accent);background:var(--lf-bg);font:700 16px/1.2 var(--lf-heading);text-align:center;text-decoration:none;padding:6px;overflow-wrap:anywhere}
  .player-paths a:is(:hover,:focus-visible){color:var(--lf-on-accent);background:var(--lf-accent)}
  .identity-card:has(.player-paths){background:linear-gradient(110deg,var(--lf-accent-wash),transparent 80%),var(--lf-surface);overflow:hidden}
  .identity-card:has(.player-paths) .avatar{width:clamp(76px,15vw,108px);height:auto;aspect-ratio:1}
</style>
