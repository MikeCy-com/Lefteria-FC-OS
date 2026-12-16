/** Presentation of the already-authorized territory catalog, not authorization. */
export type FacilityOrganization = 'lefteria_fc'|'lefteria_fc_academy';
export type FacilityKind = 'playing_field'|'training_base';

export type FacilityRecord = {
  id: string;
  name: string;
  organization_id: FacilityOrganization;
  scope_id: string;
  is_active: boolean;
  address?: string|null;
  google_maps_url?: string|null;
  academy_city_id?: string|null;
  academy_location_id?: string|null;
  playing_field_id?: string|null;
};

export type FacilityDirectorySelection = {
  organizationId: FacilityOrganization;
  scopeId: string;
  cityId: string|null;
  locationId: string|null;
  kind: FacilityKind;
  records: readonly FacilityRecord[];
  playingFields: readonly FacilityRecord[];
};

export type FacilityDirectoryEntry = {
  id: string;
  name: string;
  address: string|null;
  mapUrl: string|null;
  mapStatus: 'missing'|'available'|'unavailable';
  linkedField: {id:string;name:string}|null;
  linkedFieldStatus: 'none'|'available'|'unavailable';
};

export type FacilityDirectory = {
  entries: FacilityDirectoryEntry[];
  visibleEntries: FacilityDirectoryEntry[];
  total: number;
  filteredCount: number;
};

const textValue = (value: unknown): string|null =>
  typeof value==='string' ? value.trim()||null : null;

// Google's published domain list, verified 16 December 2026:
// https://www.google.com/supported_domains
// Exact host membership preserves country links without trusting lookalike
// suffixes such as google.com.example. No runtime network lookup is needed.
const googleDomains = new Set((
  'google.com google.ad google.ae google.com.af google.com.ag google.al google.am '+
  'google.co.ao google.com.ar google.as google.at google.com.au google.az google.ba '+
  'google.com.bd google.be google.bf google.bg google.com.bh google.bi google.bj '+
  'google.com.bn google.com.bo google.com.br google.bs google.bt google.co.bw '+
  'google.by google.com.bz google.ca google.cd google.cf google.cg google.ch '+
  'google.ci google.co.ck google.cl google.cm google.cn google.com.co google.co.cr '+
  'google.com.cu google.cv google.com.cy google.cz google.de google.dj google.dk '+
  'google.dm google.com.do google.dz google.com.ec google.ee google.com.eg google.es '+
  'google.com.et google.fi google.com.fj google.fm google.fr google.ga google.ge '+
  'google.gg google.com.gh google.com.gi google.gl google.gm google.gr google.com.gt '+
  'google.gy google.com.hk google.hn google.hr google.ht google.hu google.co.id '+
  'google.ie google.co.il google.im google.co.in google.iq google.is google.it '+
  'google.je google.com.jm google.jo google.co.jp google.co.ke google.com.kh '+
  'google.ki google.kg google.co.kr google.com.kw google.kz google.la google.com.lb '+
  'google.li google.lk google.co.ls google.lt google.lu google.lv google.com.ly '+
  'google.co.ma google.md google.me google.mg google.mk google.ml google.com.mm '+
  'google.mn google.com.mt google.mu google.mv google.mw google.com.mx google.com.my '+
  'google.co.mz google.com.na google.com.ng google.com.ni google.ne google.nl '+
  'google.no google.com.np google.nr google.nu google.co.nz google.com.om '+
  'google.com.pa google.com.pe google.com.pg google.com.ph google.com.pk google.pl '+
  'google.pn google.com.pr google.ps google.pt google.com.py google.com.qa google.ro '+
  'google.ru google.rw google.com.sa google.com.sb google.sc google.se google.com.sg '+
  'google.sh google.si google.sk google.com.sl google.sn google.so google.sm '+
  'google.sr google.st google.com.sv google.td google.tg google.co.th google.com.tj '+
  'google.tl google.tm google.tn google.to google.com.tr google.tt google.com.tw '+
  'google.co.tz google.com.ua google.co.ug google.co.uk google.com.uy google.co.uz '+
  'google.com.vc google.co.ve google.co.vi google.com.vn google.vu google.ws '+
  'google.rs google.co.za google.co.zm google.co.zw google.cat'
).split(/\s+/));

function mapLink(value: unknown): Pick<FacilityDirectoryEntry,'mapUrl'|'mapStatus'> {
  if (value==null || typeof value==='string' && !value.trim())
    return {mapUrl:null,mapStatus:'missing'};
  // Match the existing catalog's HTTPS Google Maps shapes. Do not fetch a
  // preview or expose an invalid stored value as a clickable external URL.
  if (typeof value!=='string' || value.length>2048 ||
      /[\s\u0000-\u001f\u007f-\u009f]/u.test(value) ||
      !/^https:\/\/(?:(?:www\.)?google\.[a-z.]+\/maps(?:\/|\?|$)|maps\.app\.goo\.gl\/)/.test(value))
    return {mapUrl:null,mapStatus:'unavailable'};
  try {
    const url = new URL(value);
    const host = url.hostname.replace(/^www\./,'');
    // URL parsing resolves dot segments: a raw /maps/../url prefix is not a
    // Maps destination after normalization.
    const mapsPath = url.pathname==='/maps' || url.pathname.startsWith('/maps/');
    const knownMap = googleDomains.has(host) && mapsPath || url.hostname==='maps.app.goo.gl';
    if (url.protocol==='https:' && !url.username && !url.password && knownMap)
      return {mapUrl:value,mapStatus:'available'};
  } catch { /* Invalid stored URLs remain non-clickable. */ }
  return {mapUrl:null,mapStatus:'unavailable'};
}

function searchKey(value: string): string {
  return value.normalize('NFD').replace(/\p{M}/gu,'')
    .toLocaleLowerCase('el-CY').replaceAll('ς','σ');
}

export function buildFacilityDirectory(
  selection: FacilityDirectorySelection, query=''
): FacilityDirectory {
  const {organizationId,scopeId,cityId,locationId,kind,records,playingFields} = selection;
  const validContext = !!textValue(scopeId) &&
    (organizationId==='lefteria_fc' || organizationId==='lefteria_fc_academy' &&
      !!textValue(cityId) && (kind==='playing_field' || !!textValue(locationId)));
  const inScope = (record: FacilityRecord) => validContext && !!record &&
    !!textValue(record.id) && !!textValue(record.name) && record.is_active===true &&
    record.organization_id===organizationId && record.scope_id===scopeId;
  const linkedFields = new Map<string,FacilityRecord>();
  for (const field of playingFields)
    if (inScope(field) && !linkedFields.has(field.id)) linkedFields.set(field.id,field);

  // City-wide fields remain available without selecting a location. Training
  // bases additionally belong to the selected Academy city and location.
  const entries = records.filter(record=>inScope(record) &&
    (kind==='playing_field' || (organizationId==='lefteria_fc'
      ? record.academy_city_id==null && record.academy_location_id==null
      : record.academy_city_id===cityId && record.academy_location_id===locationId))
  ).map((record): FacilityDirectoryEntry=>{
    const linkedId = kind==='training_base' ? record.playing_field_id : null;
    const hasLinkedId = linkedId!=null && linkedId!=='';
    const linked = typeof linkedId==='string' ? linkedFields.get(linkedId) : undefined;
    return {
      id:record.id, name:record.name.trim(), address:textValue(record.address),
      ...mapLink(record.google_maps_url),
      linkedField:linked?{id:linked.id,name:linked.name.trim()}:null,
      linkedFieldStatus:linked?'available':hasLinkedId?'unavailable':'none'
    };
  });
  const term = searchKey(query.trim());
  const visibleEntries = entries.filter(entry=>!term ||
    [entry.name,entry.address??''].some(value=>searchKey(value).includes(term)));
  // Keep the authorized server's catalog order; filtering does not mutate it.
  return {entries,visibleEntries,total:entries.length,filteredCount:visibleEntries.length};
}
