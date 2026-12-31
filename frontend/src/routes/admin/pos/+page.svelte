<script lang="ts">
  import ChoiceSearch from '../../../lib/ui/ChoiceSearch.svelte';
  import ContextHint from '../../../lib/ui/ContextHint.svelte';
  import ImageResolutionHint from '../../../lib/ui/ImageResolutionHint.svelte';
  import AdminStatTile from '../../../lib/admin/AdminStatTile.svelte';
  import { getContext, onMount, onDestroy, tick } from 'svelte';
  import ImageFilePicker from '../../../lib/ui/ImageFilePicker.svelte';
  import { createApiClient } from '../../../lib/api/client.ts';
  import { validWebsiteMediaAlt, parseWebsiteMediaUpload, websiteMediaUploadError, managedWebsiteMediaUrl } from '../../../lib/admin/website-media-upload.ts';
  import IconAction from '../../../lib/public/IconAction.svelte';
  import RecordActions from '../../../lib/public/RecordActions.svelte';
  import { browser } from '$app/env';
  import { goto } from '$app/navigation';
  import { page } from '$app/state';
  import { resolveWorkspaceSection } from '../../../lib/admin/workspace-sections.ts';
  import { ADMIN_AUTH_CONTEXT, type AdminAuthController } from '../../../lib/admin/controller.ts';
  import { hasAdminPermission } from '../../../lib/admin/permissions.ts';
  import AdminFrame from '../../../lib/admin/AdminFrame.svelte';
  import { scopedAdminOrganization } from '../../../lib/admin/admin-organization.ts';
  import { canReadPosSiteSales, inboxReview } from '../../../lib/admin/admin-inbox.ts';
  import AdminSessionStatus from '../../../lib/admin/AdminSessionStatus.svelte';
  import AdminPosBasketPreview from '../../../lib/admin/AdminPosBasketPreview.svelte';
  import AdminPosLocationsPanel from '../../../lib/admin/AdminPosLocationsPanel.svelte';
  import AdminPosCashierShiftsPanel from '../../../lib/admin/AdminPosCashierShiftsPanel.svelte';
  import AdminPosSitesPanel from '../../../lib/admin/AdminPosSitesPanel.svelte';
  import AdminPosFinanceHandoffPanel from '../../../lib/admin/AdminPosFinanceHandoffPanel.svelte';
  import AdminPosTerminalLink from '../../../lib/admin/AdminPosTerminalLink.svelte';

  type Organization = 'lefteria_fc' | 'lefteria_fc_academy';
  type Category = { id: string; name: string; active: boolean; version: number };
  type Variant = { id: string; name: string; cost_cents: number; price_cents: number };
  type Product = { id: string; category_id: string; name: string; image_url: string | null;
    active: boolean; version: number; variants: Variant[] };
  type Catalog = { organization_id: Organization; categories: Category[]; products: Product[] };
  const auth = getContext<AdminAuthController>(ADMIN_AUTH_CONTEXT);
  const api = createApiClient({ baseUrl: browser ? window.location.origin : '' });
  const actorId = $derived($auth.session?.user.id);

  const assignments = $derived(
    $auth.status === 'authenticated' && $auth.session &&
    hasAdminPermission($auth.session.user.permissions, 'shop:read')
      ? $auth.session.user.organizations.filter((org): org is typeof org & {id: Organization} =>
          org.id === 'lefteria_fc' || org.id === 'lefteria_fc_academy')
      : []
  );
  // Cashiers receive no catalog or finance capability. Their one linked
  // organization is fixed when the Super Admin creates the credential.
  const cashierOwner = $derived(
    $auth.status === 'authenticated' && $auth.session?.user.role === 'cashier'
      ? ($auth.session.user.organizations.find(org =>
          org.id === 'lefteria_fc' || org.id === 'lefteria_fc_academy')?.id as Organization | undefined) ?? null
      : null
  );
  let owner = $state<Organization | null>(null);
  const review = $derived(inboxReview(page.url.search,'orders'));
  const canReadSites = $derived($auth.status==='authenticated' && canReadPosSiteSales($auth.session?.user,owner));
  let catalog = $state<Catalog | null>(null);
  let cashierView = $state<'shifts'|'install'>('shifts');
  let registerLocked = $state(false);
  let productQuery = $state('');
  let categoryQuery = $state('');
  let categoryFilter = $state('');
  let productState = $state<'all'|'active'|'archived'>('all');
  const normalize = (text:string) => text.normalize('NFD').replace(/\p{M}/gu,'').toUpperCase().trim();
  const keyword = $derived(normalize(productQuery));
  const filteredCategories = $derived(catalog?.categories.filter(c =>
    normalize(c.name).includes(normalize(categoryQuery))) ?? []);
  const filteredProducts = $derived(catalog?.products.filter(p =>
    (!categoryFilter || p.category_id===categoryFilter) &&
    (productState==='all' || p.active===(productState==='active')) &&
    (!keyword || normalize(p.name).includes(keyword) || p.variants.some(v =>
      normalize(v.name).includes(keyword) || normalize(v.id).includes(keyword)))) ?? []);
  function clearProducts(){
    productQuery='';categoryFilter='';productState='all';
  }
  async function focusControl(id:string){
    await tick();
    document.getElementById(id)?.focus();
  }
  function browseCategory(id:string){
    clearProducts();
    categoryFilter=id;
    window.location.hash='pos-products-heading';
    sectionHash=window.location.hash;
    void focusControl('pos-product-query');
  }
  let busy = $state(false);
  let unavailable = $state(false);
  let retry = $state(0);
  const canEdit = $derived(
    $auth.status === 'authenticated' && $auth.session &&
    hasAdminPermission($auth.session.user.permissions, 'shop:write') &&
    !!owner && assignments.some(org => org.id === owner)
  );
  type Section='pos-basket'|'pos-categories-heading'|'pos-products-heading'|'pos-sites'|'pos-shifts'|'pos-finance'|'pos-stock';
  const sections=$derived<Section[]>([
    'pos-basket','pos-categories-heading','pos-products-heading',
    ...(canReadSites?['pos-sites' as const]:[]),
    ...(canEdit&&owner&&$auth.session&&['manager','super_admin'].includes($auth.session.user.role)?['pos-shifts' as const]:[]),
    ...(canEdit&&owner&&$auth.session?.user.role==='super_admin'&&hasAdminPermission($auth.session.user.permissions,'finance:read')?['pos-finance' as const]:[]),
    ...(owner&&$auth.session?.user.role==='super_admin'?['pos-stock' as const]:[])
  ]);
  let sectionHash=$state(browser?window.location.hash:'');
  onMount(()=>{
    const sync=()=>{sectionHash=window.location.hash;};
    sync();
    window.addEventListener('hashchange',sync);
    window.addEventListener('popstate',sync);
    return()=>{
      window.removeEventListener('hashchange',sync);
      window.removeEventListener('popstate',sync);
    };
  });
  $effect(()=>{
    // Also track route-driven navigation from the main sidebar.
    void page.url.href;
    if(browser)sectionHash=window.location.hash;
  });
  const activeSection=$derived(resolveWorkspaceSection(sectionHash,sections,'pos-basket',
    {'pos-editor-heading':'pos-categories-heading','pos-products-editor-heading':'pos-products-heading'}));
  function selectSection(event:MouseEvent,section:Section){
    if(event.button!==0||event.ctrlKey||event.metaKey||event.altKey||event.shiftKey)return;
    event.preventDefault();
    if(!sections.includes(section))return;
    // Native fragment history does not remount editors or discard drafts.
    window.location.hash=section;
    sectionHash=window.location.hash;
    if(section==='pos-products-heading'&&showProductForm)void focusControl('pos-product-name');
    if(section==='pos-categories-heading'&&showCategoryForm)void focusControl('pos-category-name');
  }

  let showCategoryForm = $state(false);
  let editingId = $state<string | null>(null);
  let expectedVersion = $state<number | null>(null);
  let categoryName = $state('');
  let categoryActive = $state(true);
  let writing = $state(false);
  let writeError = $state<string | null>(null);


  type VariantInput = { id: string; name: string; cost: string; price: string };
  let showProductForm = $state(false);
  let editingProductId = $state<string | null>(null);
  let productVersion = $state<number | null>(null);
  let productCategory = $state('');
  let productName = $state('');
  let productImage = $state('');
  let productActive = $state(true);
  let productVariants = $state<VariantInput[]>([]);
  let productWriting = $state(false);
  let productError = $state<string | null>(null);
  let productImageAlt = $state('');
  let uploadingProductImage = $state(false);
  let productMediaError = $state('');
  type ProductImageAttempt = { file: File; key: string; scope: string; id: string; organization: Organization;
    alt: string; previous: string };
  let productMediaAttempt = $state.raw<ProductImageAttempt|null>(null);
  let stagedProductImage = $state<{ previous: string }|null>(null);
  let productMediaRequest: AbortController|null = null;
  let disposed = false;

  function productMediaScope() {
    return JSON.stringify([$auth.status,actorId,$auth.session?.user.role,$auth.session?.user.permissions,
      assignments.map(org=>org.id),owner,editingProductId,productVersion,retry,canEdit,showProductForm]);
  }
  function currentProductMedia(attempt: ProductImageAttempt) {
    return !disposed&&productMediaAttempt===attempt&&canEdit&&showProductForm&&!registerLocked&&
      !!catalog&&catalog.organization_id===owner&&owner===attempt.organization&&
      editingProductId===attempt.id&&productMediaScope()===attempt.scope&&
      productImageAlt===attempt.alt&&productImage===attempt.previous;
  }
  function cancelProductMedia() {
    productMediaRequest?.abort();
    productMediaAttempt=null;productMediaError='';stagedProductImage=null;
  }
  function discardProductImage() {
    if(productWriting||!stagedProductImage)return;
    productImage=stagedProductImage.previous;
    stagedProductImage=null;productImageAlt='';
  }
  onDestroy(()=>{disposed=true;productMediaRequest?.abort();});
  $effect(()=>{
    const attempt=productMediaAttempt;
    if(attempt&&!currentProductMedia(attempt))cancelProductMedia();
  });
  function beginProductMedia(file:File) {
    if(productMediaAttempt||stagedProductImage||productWriting||writing||busy||!canEdit||!owner||!catalog||!showProductForm||
      registerLocked||!editingProductId||productVersion===null||!validWebsiteMediaAlt(productImageAlt)||
      !catalog.products.some(p=>p.id===editingProductId&&p.version===productVersion))return;
    const attempt:ProductImageAttempt={file,key:crypto.randomUUID(),scope:productMediaScope(),
      id:editingProductId,organization:owner,alt:productImageAlt,previous:productImage};
    productMediaAttempt=attempt;void uploadProductImage(attempt);
  }
  async function uploadProductImage(attempt:ProductImageAttempt) {
    if(productWriting||writing||busy||!currentProductMedia(attempt))return;
    const controller=new AbortController();
    productMediaRequest=controller;productWriting=true;uploadingProductImage=true;
    productError=null;productMediaError='';
    try {
      const { response, data } = await api.POST('/api/admin/pos/products/{id}/media', {
        credentials: 'same-origin', cache: 'no-store', signal: controller.signal,
        params: {
          query: { organization_id: attempt.organization }, path: { id: attempt.id },
          header: { 'X-Lefteria-Admin': '1', 'Idempotency-Key': attempt.key }
        },
        headers: { Accept: 'application/json' },
        body: { alt: attempt.alt, file: attempt.file },
        bodySerializer: ({ alt, file }) => {
          const form = new FormData();
          form.append('alt', alt);
          form.append('file', file, attempt.file.name);
          return form;
        }
      });
      if(controller.signal.aborted||!currentProductMedia(attempt))return;
      if(response.status===401){auth.invalidateSession();cancelProductMedia();return;}
      if(response.status===403){void auth.bootstrap();cancelProductMedia();productError='Η πρόσβαση στο προϊόν άλλαξε.';return;}
      if(!response.ok)throw Error(response.status===404?
        'Το προϊόν δεν βρέθηκε. Ανανεώστε τον κατάλογο.':websiteMediaUploadError(response.status));
      const uploaded=parseWebsiteMediaUpload(data);
      if(!uploaded)throw Error('Η απόκριση μεταφόρτωσης δεν επαληθεύτηκε.');
      stagedProductImage={previous:attempt.previous};
      productImage=uploaded.url;productMediaAttempt=null;
    } catch(error) {
      if(!controller.signal.aborted&&currentProductMedia(attempt))
        productMediaError=error instanceof Error?error.message:'Η μεταφόρτωση απέτυχε. Δοκιμάστε ξανά.';
    } finally {
      if(productMediaRequest===controller){
        productMediaRequest=null;productWriting=false;uploadingProductImage=false;
      }
    }
  }

  function newVariant(index: number): VariantInput {
    return { id: 'variant_' + index, name: '', cost: '0.00', price: '1.00' };
  }
  function startNewProduct() {
    if (!canEdit || !catalog || productWriting || !catalog.categories.some(c => c.active)) return;
    cancelProductMedia();productImageAlt='';
    editingProductId = null;
    productVersion = null;
    productCategory = catalog.categories.find(c => c.active)?.id ?? '';
    productName = '';
    productImage = '';
    productActive = true;
    productVariants = [newVariant(1)];
    productError = null;
    showProductForm = true;
    void focusControl('pos-product-name');
  }
  function editProduct(product: Product) {
    if (!canEdit || !catalog || showProductForm || productWriting) return;
    cancelProductMedia();productImageAlt='';
    editingProductId = product.id;
    productVersion = product.version;
    productCategory = product.category_id;
    productName = product.name;
    productImage = product.image_url ?? '';
    productActive = product.active;
    productVariants = product.variants.map(v => ({
      id: v.id, name: v.name,
      cost: (v.cost_cents / 100).toFixed(2),
      price: (v.price_cents / 100).toFixed(2)
    }));
    productError = null;
    showProductForm = true;
    void focusControl('pos-product-name');
  }
  function centsFromEuros(value: string): number | null {
    if (!/^\d{1,6}([.,]\d{1,2})?$/.test(value)) return null;
    const [whole, decimal = ''] = value.replace(',', '.').split('.');
    const cents = Number(whole) * 100 + Number(decimal.padEnd(2, '0'));
    return Number.isSafeInteger(cents) && cents <= 10000000 ? cents : null;
  }
  function verifiedProduct(raw: unknown, id: string | null, name: string,
    expectedVariants: { id: string; name: string; cost_cents: number; price_cents: number }[]): boolean {
    if (!raw || typeof raw !== 'object' || Array.isArray(raw)) return false;
    const item = raw as Record<string, unknown>;
    if (typeof item.id !== 'string' || !(id === null ? /^prod_[0-9a-f]{32}$/.test(item.id) : item.id === id) ||
        item.category_id !== productCategory || item.name !== name ||
        item.active !== productActive || item.image_url !== (productImage || null) ||
        !Number.isSafeInteger(item.version) || (item.version as number) < 0 ||
        !Array.isArray(item.variants) || item.variants.length !== expectedVariants.length) return false;
    const confirmed = item.variants as unknown[];
    return expectedVariants.every(wanted => confirmed.some((value: unknown) => {
      if (!value || typeof value !== 'object' || Array.isArray(value)) return false;
      const actual = value as Record<string, unknown>;
      return actual.id === wanted.id && actual.name === wanted.name &&
        actual.cost_cents === wanted.cost_cents && actual.price_cents === wanted.price_cents;
    }));
  }
  async function saveProduct() {
    if (!browser || !canEdit || !owner || !showProductForm || productMediaAttempt || productWriting || registerLocked ||
        !catalog || busy || writing) return;
    const selectedOwner = owner;
    const userId = $auth.session?.user.id;
    const currentId = editingProductId;
    const name = productName;
    const image = productImage;
    const selectedCategory = productCategory;
    if (!name || name.length > 100 || name !== name.trim() ||
        !catalog.categories.some(c => c.id === selectedCategory && c.active) ||
        !Array.isArray(productVariants) || productVariants.length < 1 ||
        productVariants.length > 16 || (image && ((!/^https:\/\/[^\s]+$/.test(image) &&
        !(currentId!==null&&managedWebsiteMediaUrl(image))) ||
        image.length > 2048 || /[\x00-\x1f\x7f]/.test(image))) ||
        (currentId !== null && (productVersion === null ||
        !Number.isSafeInteger(productVersion) || productVersion < 0))) {
      productError = 'Ελέγξτε την κατηγορία, το όνομα, τις παραλλαγές και την έκδοση του προϊόντος.';
      return;
    }
    const variants: { id: string; name: string; cost_cents: number; price_cents: number }[] = [];
    const ids = new Set<string>();
    for (const variant of productVariants) {
      const cost = centsFromEuros(variant.cost);
      const price = centsFromEuros(variant.price);
      if (!/^[A-Za-z0-9_-]{1,60}$/.test(variant.id) || !variant.name ||
          variant.name !== variant.name.trim() || variant.name.length > 80 ||
          ids.has(variant.id) || cost === null || price === null || price <= 0) {
        productError = 'Κάθε παραλλαγή χρειάζεται μοναδικό κωδικό, όνομα και έγκυρα ποσά σε €.';
        return;
      }
      ids.add(variant.id);
      variants.push({id:variant.id,name:variant.name,cost_cents:cost,price_cents:price});
    }
    productWriting = true;
    productError = null;
    try {
      const query = new URLSearchParams({organization_id:selectedOwner});
      const target = '/api/admin/pos/products' +
        (currentId === null ? '' : '/' + encodeURIComponent(currentId)) + '?' + query.toString();
      const payload = {
        category_id:selectedCategory,name,image_url:image || null,active:productActive,variants,
        ...(currentId === null ? {} : {expected_version:productVersion})
      };
      const response = await fetch(target,{
        method:currentId===null ? 'POST' : 'PUT',
        credentials:'same-origin',cache:'no-store',
        headers:{'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body:JSON.stringify(payload)
      });
      if (owner !== selectedOwner || $auth.session?.user.id !== userId || !canEdit) return;
      if (response.status===401 || response.status===403) {
        void auth.bootstrap();
        showProductForm=false;
        throw new Error('Η πρόσβαση άλλαξε. Επαληθεύστε ξανά τη σύνδεσή σας.');
      }
      if (response.status===409) {
        showProductForm=false;
        retry++;
        throw new Error('Το προϊόν άλλαξε. Ο κατάλογος ανανεώνεται πριν από νέα αποθήκευση.');
      }
      if (!response.ok) throw new Error('Το προϊόν δεν αποθηκεύτηκε. Ελέγξτε τα στοιχεία και τα ποσά.');
      const result: unknown = await response.json();
      if (!verifiedProduct(result,currentId,name,variants))
        throw new Error('Η επιβεβαίωση προϊόντος ή παραλλαγών δεν ήταν έγκυρη.');
      showProductForm=false;
      retry++;
    } catch(error) {
      if (owner===selectedOwner && $auth.session?.user.id===userId)
        productError=error instanceof Error ? error.message : 'Η αλλαγή δεν ολοκληρώθηκε.';
    } finally { productWriting=false; }
  }

  const euro = (cents: number) => new Intl.NumberFormat('el-CY',
    { style: 'currency', currency: 'EUR' }).format(cents / 100);

  function isCatalog(raw: unknown, selected: Organization): raw is Catalog {
    if (raw === null || typeof raw !== 'object' || Array.isArray(raw)) return false;
    const value = raw as Record<string, unknown>;
    if (value.organization_id !== selected || !Array.isArray(value.categories) || !Array.isArray(value.products) ||
        value.categories.length > 100 || value.products.length > 250) return false;
    const isCategory = (entry: unknown): entry is Category => {
      if (entry === null || typeof entry !== 'object' || Array.isArray(entry)) return false;
      const item = entry as Record<string, unknown>;
      return typeof item.id === 'string' && item.id.length > 0 && typeof item.name === 'string' &&
        typeof item.active === 'boolean' && Number.isSafeInteger(item.version) && (item.version as number) >= 0;
    };
    const categories = value.categories;
    if (!categories.every(isCategory)) return false;
    return value.products.every((entry: unknown) => {
      if (entry === null || typeof entry !== 'object' || Array.isArray(entry)) return false;
      const item = entry as Record<string, unknown>;
      return typeof item.id === 'string' && item.id.length > 0 && typeof item.name === 'string' &&
        typeof item.category_id === 'string' &&
        categories.some(category => category.id === item.category_id) &&
        (item.image_url === null || typeof item.image_url === 'string') &&
        typeof item.active === 'boolean' && Number.isSafeInteger(item.version) && (item.version as number) >= 0 &&
        Array.isArray(item.variants) && item.variants.length <= 100 &&
        item.variants.every((variant: unknown) => {
          if (variant === null || typeof variant !== 'object' || Array.isArray(variant)) return false;
          const row = variant as Record<string, unknown>;
          return typeof row.id === 'string' && typeof row.name === 'string' &&
            Number.isSafeInteger(row.price_cents) && (row.price_cents as number) > 0 &&
            (row.price_cents as number) <= 10000000 &&
            Number.isSafeInteger(row.cost_cents) && (row.cost_cents as number) >= 0 &&
            (row.cost_cents as number) <= 10000000;
        });
    });
  }

  function createCategory() {
    showCategoryForm = true;
    void focusControl('pos-category-name');
    editingId = null;
    expectedVersion = null;
    categoryName = '';
    categoryActive = true;
    writeError = null;
  }

  function editCategory(category: Category) {
    if (!canEdit || showCategoryForm) return;
    showCategoryForm = true;
    void focusControl('pos-category-name');
    editingId = category.id;
    expectedVersion = category.version;
    categoryName = category.name;
    categoryActive = category.active;
    writeError = null;
  }

  async function saveCategory() {
    if (!browser || !canEdit || !owner || !showCategoryForm || writing || registerLocked) return;
    const trimmed = categoryName.trim();
    if (!trimmed || trimmed.length > 100 || trimmed !== categoryName) {
      writeError = 'Εισαγάγετε όνομα χωρίς περιττά κενά (έως 100 χαρακτήρες).';
      return;
    }
    const selected = owner;
    const currentUser = $auth.session?.user.id;
    const modifying = editingId !== null;
    if (modifying && (!Number.isSafeInteger(expectedVersion) || expectedVersion === null || expectedVersion < 0)) {
      writeError = 'Η έκδοση της κατηγορίας δεν είναι έγκυρη. Ανανεώστε τη σελίδα.';
      return;
    }
    writing = true;
    writeError = null;
    try {
      const query = new URLSearchParams({ organization_id: selected });
      const target = modifying
        ? '/api/admin/pos/categories/' + encodeURIComponent(editingId!) + '?' + query.toString()
        : '/api/admin/pos/categories?' + query.toString();
      const payload = modifying
        ? {name:trimmed,active:categoryActive,expected_version:expectedVersion}
        : {name:trimmed,active:categoryActive};
      const response = await fetch(target, {
        method: modifying ? 'PUT' : 'POST',
        credentials: 'same-origin', cache:'no-store',
        headers: {'Content-Type':'application/json','X-Lefteria-Admin':'1'},
        body: JSON.stringify(payload)
      });
      if (owner !== selected || $auth.session?.user.id !== currentUser || !canEdit) return;
      if (response.status === 401 || response.status === 403) {
        void auth.bootstrap();
        showCategoryForm = false;
        throw new Error('Η πρόσβαση άλλαξε. Επαληθεύστε ξανά τη σύνδεσή σας.');
      }
      if (response.status === 409) {
        showCategoryForm = false;
        retry++;
        throw new Error('Η κατηγορία άλλαξε. Ο κατάλογος ανανεώνεται.');
      }
      if (!response.ok) throw new Error('Η αλλαγή δεν αποθηκεύτηκε. Ελέγξτε τα στοιχεία σας.');
      const value: unknown = await response.json();
      if (value === null || typeof value !== 'object' || Array.isArray(value) ||
          !('id' in value) || typeof value.id !== 'string' ||
          !('name' in value) || value.name !== trimmed ||
          !('active' in value) || value.active !== categoryActive ||
          !('version' in value) || !Number.isSafeInteger(value.version))
        throw new Error('Η επιβεβαίωση αποθήκευσης δεν είναι έγκυρη.');
      showCategoryForm = false;
      retry++;
    } catch (error) {
      if (owner === selected && $auth.session?.user.id === currentUser)
        writeError = error instanceof Error ? error.message : 'Η αλλαγή δεν ολοκληρώθηκε.';
    } finally { writing = false; }
  }

  $effect(() => {
    const selected = owner;
    const permission = canEdit;
    void selected; void permission; void actorId;
    categoryQuery='';clearProducts();cashierView='shifts';
    showCategoryForm = false;
    editingId = null;
    expectedVersion = null;
    writeError = null;
    cancelProductMedia();productImageAlt='';
    showProductForm = false;
    editingProductId = null;
    productVersion = null;
    productError = null;
  });

  $effect(() => {
    if (browser && $auth.status === 'anonymous') void goto('/admin/login', { replace: true });
  });

  $effect(() => {
    const selected = scopedAdminOrganization($auth.session?.user ?? null, assignments.map(org => org.id));
    owner = !review ? null : review.owner===null ? selected :
      assignments.find(org => org.id === review?.owner)?.id ?? null;
  });

  $effect(() => {
    // Re-fetch if role/grants/session changes; an old owner must never remain
    // visible while an authorization response is pending.
    const sessionId = $auth.session?.user.id;
    const role = $auth.session?.user.role;
    const permissions = $auth.session?.user.permissions.join('|');
    const grants = assignments.map(org => org.id).join('|');
    const selected = owner;
    const generation = retry;
    void sessionId; void role; void permissions; void grants; void generation;

    catalog = null;
    busy = false;
    unavailable = false;

    if (!browser || $auth.status !== 'authenticated' || !$auth.session || !selected ||
        !assignments.some(org => org.id === selected)) return;
    const controller = new AbortController();
    busy = true;
    void (async () => {
      try {
        const query = new URLSearchParams({organization_id: selected});
        const response = await fetch('/api/admin/pos/catalog?' + query.toString(), {
          method:'GET', credentials:'same-origin', cache:'no-store', signal: controller.signal
        });
        if (controller.signal.aborted) return;
        if (response.status === 401) {
          void auth.bootstrap();
          throw new Error('Expired session');
        }
        if (response.status === 403) {
          void auth.bootstrap();
          throw new Error('Revoked POS permission');
        }
        if (!response.ok) throw new Error('POS catalog unavailable');
        const body: unknown = await response.json();
        if (!isCatalog(body, selected)) throw new Error('POS catalog response is not verified');
        if (!controller.signal.aborted) catalog = body;
      } catch {
        if (!controller.signal.aborted) unavailable = true;
      } finally {
        if (!controller.signal.aborted) busy = false;
      }
    })();
    return () => controller.abort();
  });
</script>

<svelte:head><title>POS & κατάστημα | Διαχείριση Λευτεριά FC</title></svelte:head>

{#if $auth.status === 'authenticated' && $auth.session}
  <AdminFrame user={$auth.session.user} active="pos" busy={$auth.busy} onLogout={() => void auth.logout()}>
    {#if $auth.session.user.role === 'cashier'}
      <header class="admin-workspace-intro" data-testid="admin-pos-cashier-only">
        <h1 class="admin-repeat-title">Το ταμείο μου</h1>
      </header>
      {#if cashierOwner&&hasAdminPermission($auth.session.user.permissions,'shop:operate')}
        <span class="admin-organization-context-label">{$auth.session.user.organizations.find(org=>org.id===cashierOwner)?.name}</span>
        <div class="admin-workspace-tabs" role="group" aria-label="Εργασίες ταμία">
          <button type="button" aria-pressed={cashierView==='shifts'} onclick={()=>cashierView='shifts'}>Βάρδια ταμείου</button>
          <button type="button" aria-pressed={cashierView==='install'} onclick={()=>cashierView='install'}>Εφαρμογή POS</button>
        </div>
        <div hidden={cashierView!=='shifts'}>
          <AdminPosCashierShiftsPanel owner={cashierOwner}
            actorId={$auth.session.user.id}
            onExpired={()=>void auth.bootstrap()} onRevoked={()=>void auth.bootstrap()}/>
        </div>
        <div hidden={cashierView!=='install'}><AdminPosTerminalLink/></div>
      {:else}
        <section class="admin-panel" role="alert">Δεν υπάρχει ενεργή ανάθεση οργανισμού για ταμείο.</section>
      {/if}
    {:else if assignments.length}
      <div class="admin-pos" data-testid="admin-pos-catalog">
        <header class="admin-workspace-intro">
          <h1>POS & κατάστημα</h1>
          <p>Η παραγωγική διασύνδεση πληρωμών και οι ανεπαλήθευτες πωλήσεις παραμένουν ανενεργές.</p>
        </header>
        {#if $auth.session.user.role==='super_admin'}
          <details class="install"><summary>Εφαρμογή ταμείου · Εγκατάσταση POS</summary><AdminPosTerminalLink/></details>
        {/if}
        <section class="admin-pos-owner" aria-label="Επιλογή οργανισμού καταλόγου">
          <span class="admin-organization-context-label" data-testid="admin-pos-organization" hidden={assignments.length>1}>{assignments.find(org => org.id === owner)?.name ?? 'Δεν υπάρχει εξουσιοδοτημένος οργανισμός'}</span>
          {#if !owner}<p role="alert">Ο σύνδεσμος δεν είναι διαθέσιμος. Επιλέξτε οργανισμό.</p>
          {:else if sectionHash==='#pos-sites'&&!canReadSites}<p role="alert">Δεν έχετε πρόσβαση στα σημεία πώλησης αυτού του οργανισμού.</p>{/if}
          {#if assignments.length>1||!owner}
            <fieldset class="admin-pos-owner-actions" disabled={registerLocked} aria-label="Κατάλογοι POS">
              {#each assignments as org (org.id)}
                <button class="admin-secondary" type="button" aria-pressed={owner===org.id}
                  disabled={busy||writing||productWriting||showCategoryForm||showProductForm}
                  onclick={()=>{if(!registerLocked&&assignments.some(item=>item.id===org.id))owner=org.id;}}>{org.name}</button>
              {/each}
            </fieldset>
            {#if showCategoryForm||showProductForm}
              <p class="admin-muted">Για αλλαγή οργανισμού, αποθηκεύστε ή ακυρώστε τις ανοιχτές φόρμες.</p>
            {/if}
          {/if}
        </section>
        {#if busy}
          <section class="admin-panel" role="status" data-testid="admin-pos-loading">Φόρτωση επαληθευμένου καταλόγου…</section>
        {:else if unavailable || !catalog}
          <section class="admin-panel" role="alert" data-testid="admin-pos-unavailable">
            <p>Ο κατάλογος POS δεν είναι διαθέσιμος. Δεν εμφανίζουμε προσωρινά ή μη επαληθευμένα οικονομικά στοιχεία.</p>
            <button type="button" class="admin-secondary" onclick={() => retry++}>Δοκιμή ξανά</button>
          </section>
        {:else}
          <nav class="admin-pos-task-nav admin-workspace-tabs" aria-label="Γρήγορες ενέργειες POS">
            <a href="#pos-basket" aria-current={activeSection==='pos-basket'?'page':undefined} onclick={event=>selectSection(event,'pos-basket')}>Καλάθι</a>
            <a href="#pos-categories-heading" aria-current={activeSection==='pos-categories-heading'?'page':undefined} onclick={event=>selectSection(event,'pos-categories-heading')}>Κατηγορίες</a>
            <a href="#pos-products-heading" aria-current={activeSection==='pos-products-heading'?'page':undefined} onclick={event=>selectSection(event,'pos-products-heading')}>Προϊόντα & τιμές</a>
            {#if canReadSites}<a href="#pos-sites" aria-current={activeSection==='pos-sites'?'page':undefined} onclick={event=>selectSection(event,'pos-sites')}>Σημεία πώλησης</a>{/if}
            {#if canEdit && owner && ['manager','super_admin'].includes($auth.session.user.role)}<a href="#pos-shifts" aria-current={activeSection==='pos-shifts'?'page':undefined} onclick={event=>selectSection(event,'pos-shifts')}>Βάρδιες</a>{/if}
            {#if canEdit && owner && $auth.session.user.role==='super_admin' && hasAdminPermission($auth.session.user.permissions,'finance:read')}<a href="#pos-finance" aria-current={activeSection==='pos-finance'?'page':undefined} onclick={event=>selectSection(event,'pos-finance')}>Οικονομικές κινήσεις</a>{/if}
            {#if owner && $auth.session.user.role==='super_admin'}<a href="#pos-stock" aria-current={activeSection==='pos-stock'?'page':undefined} onclick={event=>selectSection(event,'pos-stock')}>Απόθεμα ανά τοποθεσία</a>{/if}
          </nav>
          {#if registerLocked&&activeSection!=='pos-shifts'}
            <a class="pending" href="#pos-shifts" onclick={event=>selectSection(event,'pos-shifts')}>
              Ολοκληρώστε την εκκρεμή πράξη ταμείου πριν αλλάξετε οργανισμό ή αποθηκεύσετε τον κατάλογο →
            </a>
          {/if}
          {#if showCategoryForm&&activeSection!=='pos-categories-heading'}
            <a class="pending" href="#pos-categories-heading" onclick={event=>selectSection(event,'pos-categories-heading')}>Συνέχεια επεξεργασίας κατηγορίας →</a>
          {/if}
          {#if showProductForm&&activeSection!=='pos-products-heading'}
            <a class="pending" href="#pos-products-heading" onclick={event=>selectSection(event,'pos-products-heading')}>Συνέχεια επεξεργασίας προϊόντος →</a>
          {/if}
          <div class="admin-pos-stats admin-stat-grid" aria-label="Στοιχεία πραγματικού καταλόγου">
            <AdminStatTile icon="file" label="Κατηγορίες" value={catalog.categories.length}/>
            <AdminStatTile icon="bag" label="Προϊόντα" value={catalog.products.length}/>
            <AdminStatTile icon="more" label="Παραλλαγές" value={catalog.products.reduce((count, p) => count + p.variants.length, 0)}/>
          </div>
          {#if owner && $auth.session && canReadSites}
            <div id="pos-sites" data-workspace-panel hidden={activeSection!=='pos-sites'}><AdminPosSitesPanel owner={owner as Organization}
              requestedSite={review?.owner===owner?review?.site:null} requestedSale={review?.owner===owner?review?.sale:null}
              actorId={$auth.session.user.id}
              canProvision={$auth.session.user.role==='super_admin'}
              onExpired={()=>void auth.bootstrap()} onRevoked={()=>void auth.bootstrap()}/></div>
          {/if}
          {#if canEdit && $auth.session && ['manager','super_admin'].includes($auth.session.user.role) && owner}
            <div id="pos-shifts" data-workspace-panel hidden={activeSection!=='pos-shifts'}><AdminPosCashierShiftsPanel owner={owner as Organization} actorId={$auth.session.user.id}
              catalogWriting={writing||productWriting} onLockChange={locked=>registerLocked=locked}
              onExpired={()=>void auth.bootstrap()} onRevoked={()=>void auth.bootstrap()}/></div>
          {/if}
          {#if canEdit && $auth.session && $auth.session.user.role==='super_admin' &&
            hasAdminPermission($auth.session.user.permissions,'finance:read') && owner}
            <div id="pos-finance" data-workspace-panel hidden={activeSection!=='pos-finance'}><AdminPosFinanceHandoffPanel owner={owner as Organization}
              actorId={$auth.session.user.id}
              onExpired={()=>void auth.bootstrap()} onRevoked={()=>void auth.bootstrap()}/></div>
          {/if}
          {#if canEdit}
            <section class="admin-panel admin-pos-editor" aria-labelledby="pos-editor-heading" data-workspace-panel hidden={activeSection!=='pos-categories-heading'} data-testid="admin-pos-category-editor">
              <div class="admin-pos-editor-heading">
                <div>
                  <h2 id="pos-editor-heading">{showCategoryForm?(editingId?'Επεξεργασία κατηγορίας':'Νέα κατηγορία'):'Κατηγορίες καταλόγου'}</h2>
                </div>
                {#if !showCategoryForm}
                  <button type="button" class="admin-secondary" disabled={writing} onclick={createCategory}>Προσθήκη κατηγορίας</button>
                {/if}
              </div>
              {#if showCategoryForm}
                <form class="admin-pos-category-form" data-testid="admin-pos-category-form" onsubmit={event => {event.preventDefault(); void saveCategory();}}>
                  <label for="pos-category-name">Όνομα κατηγορίας</label>
                  <input id="pos-category-name" type="text" maxlength="100" required bind:value={categoryName} disabled={writing}/>
                  <label class="admin-pos-checkbox" for="pos-category-active">
                    <input id="pos-category-active" type="checkbox" bind:checked={categoryActive} disabled={writing}/>
                    Ενεργή
                  </label>
                  <div class="admin-pos-form-actions">
                    <button type="submit" class="admin-secondary" disabled={writing||registerLocked}>{writing ? 'Αποθήκευση…' : 'Αποθήκευση'}</button>
                    <button type="button" class="admin-secondary" disabled={writing}
                      onclick={() => {showCategoryForm=false;writeError=null;}}>Ακύρωση</button>
                  </div>
                </form>
              {/if}
              {#if writeError}
                <p role="alert" class="admin-pos-write-error">{writeError}</p>
              {/if}
            </section>
          {/if}
          {#if canEdit}
            <section class="admin-panel admin-pos-editor" aria-labelledby="pos-products-editor-heading" data-workspace-panel hidden={activeSection!=='pos-products-heading'} data-testid="admin-pos-product-editor">
              <div class="admin-pos-editor-heading">
                <div>
                  <h2 id="pos-products-editor-heading">{showProductForm?(editingProductId?'Επεξεργασία προϊόντος':'Νέο προϊόν'):'Προϊόντα & παραλλαγές'}</h2>
                </div>
                {#if !showProductForm}
                  <button type="button" class="admin-secondary" disabled={productWriting || writing || !catalog.categories.some(c => c.active)}
                    onclick={startNewProduct}>Προσθήκη προϊόντος</button>
                {/if}
              </div>
              {#if showProductForm}
                <form class="admin-pos-product-form" data-testid="admin-pos-product-form"
                  onsubmit={event => {event.preventDefault(); void saveProduct();}}>
                  <div class="admin-pos-product-fields">
                    <label>Όνομα προϊόντος
                      <input id="pos-product-name" type="text" maxlength="100" required bind:value={productName} disabled={productWriting}/>
                    </label>
                    <ChoiceSearch title="Κατηγορία προϊόντος">
                      <label>Κατηγορία
                        <select required bind:value={productCategory} disabled={productWriting}>
                          {#each catalog.categories.filter(c => c.active || c.id === productCategory) as category (category.id)}
                            <option value={category.id}>{category.name}</option>
                          {/each}
                        </select>
                      </label>
                    </ChoiceSearch>
                    <div class="pos-image-editor">
                      {#if managedWebsiteMediaUrl(productImage)}
                        <figure class="pos-image-preview">
                          <img src={productImage} alt="Ιδιωτική προεπισκόπηση προϊόντος" referrerpolicy="no-referrer"/>
                          <figcaption>Ιδιωτική εικόνα καταλόγου POS · όχι δημοσίευση στο ηλεκτρονικό κατάστημα.</figcaption>
                        </figure>
                      {/if}
                      {#if editingProductId!==null&&productVersion!==null}
                        {#if !productMediaAttempt && !stagedProductImage}
                          <label>Περιγραφή νέας εικόνας
                            <input maxlength="500" bind:value={productImageAlt} disabled={productWriting}
                              placeholder="Περιγράψτε το προϊόν"/>
                          </label>
                          {#key productMediaScope()}
                            <ImageFilePicker kind="product"
                              label={productImage?'Αντικατάσταση εικόνας προϊόντος':'Επιλογή εικόνας προϊόντος'}
                              acceptedTypes={['image/jpeg','image/png','image/webp']} maxBytes={10*1024*1024}
                              disabled={productWriting||writing||busy||registerLocked||!canEdit||!validWebsiteMediaAlt(productImageAlt)}
                              uploadDetails="JPEG, PNG ή WebP · έως 10 MiB. Προσθέστε πρώτα περιγραφή εικόνας."
                              onConfirm={beginProductMedia}/>
                          {/key}
                        {/if}
                        {#if uploadingProductImage}
                          <p role="status">Μεταφόρτωση και βελτιστοποίηση…</p>
                          <button type="button" class="admin-secondary" onclick={cancelProductMedia}>Ακύρωση μεταφόρτωσης</button>
                        {:else if productMediaError&&productMediaAttempt}
                          <p role="alert" class="admin-pos-write-error">{productMediaError}</p>
                          <div class="admin-pos-form-actions">
                            <button type="button" class="admin-secondary" disabled={productWriting||writing||busy}
                              onclick={()=>productMediaAttempt&&void uploadProductImage(productMediaAttempt)}>Δοκιμή ξανά</button>
                            <button type="button" class="admin-secondary" onclick={cancelProductMedia}>Ακύρωση μεταφόρτωσης</button>
                          </div>
                        {:else if stagedProductImage}
                          <button type="button" class="admin-secondary" disabled={productWriting}
                            onclick={discardProductImage}>Απόρριψη νέας εικόνας</button>
                        {:else if productImage}
                          <button type="button" class="admin-secondary" disabled={productWriting}
                            onclick={()=>{cancelProductMedia();productImage='';}}>Αφαίρεση εικόνας</button>
                        {/if}
                      {:else}
                        <ImageResolutionHint kind="product"/>
                        <p class="admin-muted">Αποθηκεύστε πρώτα το νέο προϊόν για να ανεβάσετε την εικόνα του.</p>
                      {/if}
                      <label>Σύνδεσμος εικόνας (προαιρετικός)
                        <input type="text" maxlength="2048" placeholder="https://" bind:value={productImage}
                          disabled={productWriting||!!productMediaAttempt||!!stagedProductImage}/>
                      </label>
                      <p class="admin-muted">Η εικόνα συνδέεται με το προϊόν μόνο μετά την αποθήκευση.</p>
                    </div>
                    <label class="admin-pos-checkbox">
                      <input type="checkbox" bind:checked={productActive} disabled={productWriting}/>
                      Ενεργό προϊόν
                    </label>
                  </div>
                  <div class="admin-pos-variant-editor">
                    <div class="admin-hint-row">
                      <h3>Παραλλαγές & ποσά (€)</h3>
                      <ContextHint label="Δεκαδικά ψηφία" context={[$auth.session?.user.id,owner,activeSection].join(':')}
                        text="Τιμές πώλησης και κόστη με έως δύο δεκαδικά."/>
                    </div>
                    <p class="admin-muted">Η αποθήκευση αντικαθιστά ολόκληρο τον κατάλογο παραλλαγών του προϊόντος.</p>
                    {#each productVariants as variant, index (index)}
                      <div class="admin-pos-variant-row">
                        <label>Κωδικός
                          <input type="text" required pattern={'[A-Za-z0-9_\\-]{1,60}'} maxlength="60"
                            bind:value={variant.id} disabled={productWriting}/>
                        </label>
                        <label>Όνομα / μέγεθος
                          <input type="text" required maxlength="80" bind:value={variant.name} disabled={productWriting}/>
                        </label>
                        <label>Κόστος (€)
                          <input type="text" required inputmode="decimal" pattern={'[0-9]{1,6}([.,][0-9]{1,2})?'}
                            bind:value={variant.cost} disabled={productWriting}/>
                        </label>
                        <label>Τιμή πώλησης (€)
                          <input type="text" required inputmode="decimal" pattern={'[0-9]{1,6}([.,][0-9]{1,2})?'}
                            bind:value={variant.price} disabled={productWriting}/>
                        </label>
                        <button type="button" class="admin-secondary" disabled={productWriting || productVariants.length === 1}
                          aria-label={'Αφαίρεση παραλλαγής '+(index+1)}
                          onclick={() => {productVariants=productVariants.filter((_,i)=>i!==index);}}>Αφαίρεση</button>
                      </div>
                    {/each}
                    <button type="button" class="admin-secondary" disabled={productWriting || productVariants.length >= 16}
                      onclick={() => {
                        let next=1;
                        while(productVariants.some(item => item.id === 'variant_' + next)) next++;
                        productVariants=[...productVariants,newVariant(next)];
                      }}>Προσθήκη παραλλαγής</button>
                  </div>
                  <div class="admin-pos-form-actions">
                    <button type="submit" class="admin-secondary" disabled={!!productMediaAttempt || productWriting || writing || registerLocked}>{productWriting ? 'Αποθήκευση…' : 'Αποθήκευση προϊόντος'}</button>
                    <button type="button" class="admin-secondary" disabled={productWriting}
                      onclick={() => {cancelProductMedia();showProductForm=false;productError=null;}}>Ακύρωση</button>
                  </div>
                </form>
              {/if}
              {#if productError}
                <p role="alert" class="admin-pos-write-error">{productError}</p>
              {/if}
            </section>
          {/if}
          <div id="pos-basket" data-workspace-panel hidden={activeSection!=='pos-basket'}>{#key catalog.organization_id}<AdminPosBasketPreview products={catalog.products} categories={catalog.categories} organization={catalog.organization_id}/>{/key}</div>
          <div class="admin-pos-grid admin-pos-section-grid" data-workspace-panel hidden={activeSection!=='pos-categories-heading'&&activeSection!=='pos-products-heading'}>
            <section class="admin-panel" aria-labelledby="pos-categories-heading" data-workspace-panel hidden={activeSection!=='pos-categories-heading'}>
              <h2 id="pos-categories-heading">Κατηγορίες</h2>
              {#if !catalog.categories.length}
                <p class="admin-muted" data-testid="admin-pos-empty-categories">Δεν υπάρχουν καταχωρισμένες κατηγορίες.</p>
              {:else}
                <div class="catalog-filter">
                  <label>Αναζήτηση κατηγορίας<input type="search" bind:value={categoryQuery} /></label>
                  {#if categoryQuery}<button type="button" class="admin-secondary" onclick={()=>categoryQuery=''}>Καθαρισμός</button>{/if}
                </div>
                <p class="catalog-results" role="status">{filteredCategories.length} από {catalog.categories.length} κατηγορίες</p>
                <ul class="admin-pos-categories">
                  {#each filteredCategories as category (category.id)}
                    <li>
                      <strong>{category.name}</strong>
                      <div class="admin-pos-category-actions">
                        <span class:inactive={!category.active} class="admin-pos-state">{category.active ? 'Ενεργή' : 'Αρχειοθετημένη'}</span>
                        <button type="button" class="admin-secondary" aria-label={'Προϊόντα · '+category.name}
                          onclick={()=>browseCategory(category.id)}>Προϊόντα →</button>
                        {#if canEdit}
                          <RecordActions label={'Ενέργειες κατηγορίας: '+category.name} context={JSON.stringify([$auth.session?.user.id,owner,category.id,category.version,canEdit])}>
                            {#snippet primary()}
                              <IconAction action="edit" label="Επεξεργασία" type="button" class="admin-secondary" disabled={writing||showCategoryForm} aria-label={'Επεξεργασία · '+category.name} onclick={() => editCategory(category)}/>
                            {/snippet}
                          </RecordActions>
                        {/if}
                      </div>
                    </li>
                  {:else}
                    <li>Δεν βρέθηκε κατηγορία.</li>
                  {/each}
                </ul>
              {/if}
            </section>
            <section class="admin-panel" aria-labelledby="pos-products-heading" data-workspace-panel hidden={activeSection!=='pos-products-heading'}>
              <h2 id="pos-products-heading">Προϊόντα & τιμές</h2>
              {#if !catalog.products.length}
                <p class="admin-muted" data-testid="admin-pos-empty-products">Δεν υπάρχουν καταχωρισμένα προϊόντα.</p>
              {:else}
                <div class="catalog-filter">
                  <label>Αναζήτηση προϊόντος
                    <input type="search" id="pos-product-query" bind:value={productQuery} placeholder="Όνομα, παραλλαγή ή κωδικός"/>
                  </label>
                  <ChoiceSearch title="Κατηγορία">
                    <label>Κατηγορία
                      <select bind:value={categoryFilter}>
                        <option value="">Όλες</option>
                        {#each catalog.categories as category (category.id)}
                          <option value={category.id}>{category.name}</option>
                        {/each}
                      </select>
                    </label>
                  </ChoiceSearch>
                  <label>Κατάσταση
                    <select bind:value={productState}>
                      <option value="all">Όλα</option>
                      <option value="active">Ενεργά</option>
                      <option value="archived">Αρχειοθετημένα</option>
                    </select>
                  </label>
                </div>
                <div class="catalog-results">
                  <span role="status">{filteredProducts.length} από {catalog.products.length} προϊόντα</span>
                  {#if productQuery||categoryFilter||productState!=='all'}
                    <button class="admin-secondary" type="button" onclick={clearProducts}>Καθαρισμός</button>
                  {/if}
                </div>
                <ul class="admin-pos-products" data-testid="admin-pos-products">
                  {#each filteredProducts as product (product.id)}
                    <li>
                      <div class="admin-pos-product-title">
                        <div><h3>{product.name}</h3><small>{catalog.categories.find(c => c.id === product.category_id)?.name ?? '—'}</small></div>
                        <div class="admin-pos-category-actions">
                          <span class:inactive={!product.active} class="admin-pos-state">{product.active ? 'Ενεργό' : 'Αρχειοθετημένο'}</span>
                          {#if canEdit}
                            <RecordActions label={'Ενέργειες προϊόντος: '+product.name} context={JSON.stringify([$auth.session?.user.id,owner,product.id,product.version,canEdit])}>
                              {#snippet primary()}
                                <IconAction action="edit" label="Επεξεργασία" type="button" class="admin-secondary" disabled={productWriting || writing || showProductForm} aria-label={'Επεξεργασία · '+product.name} onclick={() => editProduct(product)}/>
                              {/snippet}
                            </RecordActions>
                          {/if}
                        </div>
                      </div>
                      <ul class="admin-pos-variants">
                        {#each product.variants as variant (variant.id)}
                          <li><div><strong>{variant.name}</strong><small>{variant.id} · Κόστος {euro(variant.cost_cents)}</small></div><span>{euro(variant.price_cents)}</span></li>
                        {:else}
                          <li>Δεν υπάρχουν παραλλαγές.</li>
                        {/each}
                      </ul>
                    </li>
                  {:else}
                    <li>Δεν βρέθηκε προϊόν με αυτά τα φίλτρα.</li>
                  {/each}
                </ul>
              {/if}
            </section>
          </div>
          {#if owner && $auth.session && $auth.session.user.role==='super_admin'}
            <div id="pos-stock" data-workspace-panel hidden={activeSection!=='pos-stock'}><AdminPosLocationsPanel owner={owner as Organization}
              actorId={$auth.session.user.id}
              products={catalog.products}
              canWrite={!!canEdit&&['manager','super_admin'].includes($auth.session.user.role)}
              onExpired={()=>auth.invalidateSession()}
              onRevoked={()=>void auth.bootstrap()}/></div>
          {/if}
        {/if}
      </div>
    {:else}
      <section class="admin-panel" data-testid="admin-pos-denied"><h1>Δεν έχετε πρόσβαση στον κατάλογο POS.</h1><a href="/admin">Επιστροφή στη διαχείριση</a></section>
    {/if}
  </AdminFrame>
{:else}
  <AdminSessionStatus unavailable={$auth.status === 'unavailable'} busy={$auth.busy} error={$auth.error}
    onRetry={() => void auth.bootstrap()} onLogout={() => void auth.logout()} />
{/if}

<style>
  .pos-image-editor{display:grid;gap:8px;min-width:0}
  .pos-image-preview{display:grid;gap:6px;margin:0}
  .pos-image-preview img{display:block;width:100%;max-height:240px;object-fit:contain;background:var(--admin-surface);border:1px solid var(--admin-line)}
  .pos-image-preview figcaption{font-size:.8125rem;color:var(--admin-muted)}
  .admin-pos{width:100%;max-width:none;min-width:0;overflow-wrap:anywhere}
  .admin-pos-owner [hidden]{display:none}
  .install summary,.pending{padding:10px 0;min-height:44px;color:var(--admin-accent);font-weight:600;cursor:pointer}
  .pending{display:block}
  .catalog-filter,.catalog-results{display:flex;align-items:end;flex-wrap:wrap;gap:10px}
  .catalog-filter label{display:grid;min-width:0;flex:1 1 152px;gap:6px;color:var(--admin-muted);font-size:14px}
  .catalog-filter label:first-child{flex:2 1 245px}
  .catalog-filter :is(input,select){min-height:44px;min-width:0;width:100%;box-sizing:border-box}
  .catalog-results{margin:12px 0;justify-content:space-between;align-items:center;font-size:14px;color:var(--admin-muted)}
  .admin-pos-grid.admin-pos-section-grid{grid-template-columns:minmax(0,1fr)}
  .admin-pos-task-nav{margin:12px 0}
  .admin-pos :is([id^="pos-"]){scroll-margin-top:100px}
  .admin-pos-owner-actions{display:flex;flex-wrap:wrap;gap:8px;border:0;min-width:0;padding:0;margin:12px 0}
  .admin-pos-owner-actions button[aria-pressed=true]{border-color:var(--admin-accent-border);color:var(--admin-accent)}
  .admin-pos-owner{margin:0 0 15px}
  .admin-pos-editor{margin:0 0 15px}
  .admin-pos-editor-heading{display:flex;justify-content:space-between;align-items:center;gap:12px;flex-wrap:wrap}
  .admin-pos-editor-heading h2{margin:0}
  .admin-pos-category-form{display:flex;flex-direction:column;gap:9px;max-width:480px;margin-top:16px}
  .admin-pos-category-form>label{color:var(--admin-muted);font-size:12px}
  .admin-pos-category-form input[type=text]{width:100%}
  .admin-pos-category-form .admin-pos-checkbox{display:flex;align-items:center;gap:9px;min-height:44px}
  .admin-pos-checkbox input{width:20px;height:20px}
  .admin-pos-form-actions{display:flex;flex-wrap:wrap;gap:9px}
  .admin-pos-category-actions{display:flex;align-items:center;flex-wrap:wrap;justify-content:flex-end;gap:8px}
  .admin-pos-write-error{color:var(--admin-error-ink);margin-top:12px}

  .admin-pos-product-form{display:grid;gap:18px;margin-top:18px}
  .admin-pos-product-fields{display:grid;grid-template-columns:repeat(2,minmax(0,1fr));gap:13px;align-items:end}
  .admin-pos-product-form label{display:flex;flex-direction:column;gap:6px;color:var(--admin-muted);font-size:12px;min-width:0}
  .admin-pos-product-form input:not([type=checkbox]),.admin-pos-product-form select{width:100%;min-width:0}
  .admin-pos-product-form .admin-pos-checkbox{display:flex;flex-direction:row;align-items:center;gap:9px;min-height:44px}
  .admin-pos-variant-editor{display:grid;gap:11px}
  .admin-pos-variant-editor h3{margin:0;font-size:19px}
  .admin-pos-variant-editor p{margin:0;font-size:12px}
  .admin-pos-variant-row{display:grid;grid-template-columns:1fr 1.5fr .85fr .85fr auto;gap:9px;align-items:end;padding:12px;border:1px solid var(--admin-line);border-radius:10px;background:var(--admin-surface)}
  .admin-pos-variant-row .admin-secondary{white-space:nowrap}
  @media(max-width:1050px){.admin-pos-variant-row{grid-template-columns:repeat(2,minmax(0,1fr))}.admin-pos-variant-row .admin-secondary{justify-self:start}}
  @media(max-width:600px){.admin-pos-product-fields,.admin-pos-variant-row{grid-template-columns:minmax(0,1fr)}}
  .admin-pos-stats{margin:0 0 16px}
  .admin-pos-grid{display:grid;grid-template-columns:minmax(260px,1fr) minmax(0,1.8fr);align-items:start;gap:14px}
  .admin-pos-grid>section{min-width:0;margin:0}
  .admin-pos-categories,.admin-pos-products,.admin-pos-variants{padding:0;margin:0;list-style:none}
  .admin-pos-categories>li{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:center;gap:10px;min-height:55px;border-top:1px solid var(--admin-line);padding:10px 0;font-size:15px}
  .admin-pos-state{display:inline-flex;flex:0 0 auto;font-size:13px;color:var(--admin-accent);padding:5px 7px;border-inline-start:2px solid currentColor;background:var(--admin-tint)}
  .admin-pos-state.inactive{background:var(--admin-soft);border-color:var(--admin-line);color:var(--admin-muted)}
  .admin-pos-products{display:grid;grid-template-columns:repeat(auto-fit,minmax(min(100%,385px),1fr));gap:12px}
  .admin-pos-products>li{padding:14px;border:1px solid var(--admin-line);background:var(--admin-surface)}
  .admin-pos-product-title{display:flex;flex-wrap:wrap;justify-content:space-between;align-items:start;gap:12px}
  .admin-pos-product-title h3{margin:0 0 4px;font-size:19px;overflow-wrap:anywhere}
  .admin-pos-product-title small,.admin-pos-variants small{display:block;color:var(--admin-muted);font-size:13px}
  .admin-pos-variants{margin:12px 0 0 0;display:grid;gap:6px}
  .admin-pos-variants li{display:flex;justify-content:space-between;gap:12px;padding:10px 0;border-top:1px solid var(--admin-line)}
  .admin-pos-variants strong{font-size:15px}
  .admin-pos-variants>li>span{white-space:nowrap;color:var(--admin-accent);font-family:'Fira Sans Extra Condensed',sans-serif;font-size:19px}
  @media(max-width:800px){.admin-pos-grid{grid-template-columns:minmax(0,1fr)}}
  @media(max-width:620px){
    .admin-pos-task-nav a,.admin-pos-owner-actions button{flex:auto}
    .admin-pos-category-actions{justify-content:start}
    .catalog-filter label{flex-basis:128px}
  }
  @media(max-width:375px){
    .admin-pos .admin-pos-task-nav{display:grid;grid-template-columns:repeat(2,minmax(0,1fr))}
    .admin-pos-task-nav a{min-width:0;text-align:center}
  }
</style>
