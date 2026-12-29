// Presentation recommendations, not upload acceptance rules.
export const imageRecommendations = {
  article: {width:1600,height:900,detail:'Το βασικό θέμα κοντά στο κέντρο, ώστε να παραμένει ορατό στις κάρτες νέων.'},
  logo: {width:1200,height:1200,detail:'Διαφανής τετράγωνος καμβάς, κατά προτίμηση PNG. Διατηρήστε τις αναλογίες του λογοτύπου.'},
  stadium: {width:1920,height:1080,detail:'Οριζόντια φωτογραφία με το γήπεδο στο κέντρο.'},
  partner: {width:1600,height:900,detail:'Κρατήστε το πρόσωπο ή το βασικό θέμα στο κέντρο.'},
  product: {width:1200,height:1200,detail:'Ολόκληρο το προϊόν μέσα στον καμβά, με καθαρό φόντο.'},
  'academy-group': {width:1920,height:1080,detail:'Οριζόντια φωτογραφία με ολόκληρη την ομάδα, χωρίς ονόματα ή προσωπικά στοιχεία.'},
  portrait: {width:800,height:1000,detail:'Πρόσωπο στο κέντρο, με χώρο γύρω από το κεφάλι.'},
  avatar: {width:512,height:512,detail:'Το πρόσωπο στο κέντρο, κατάλληλο για κυκλική προεπισκόπηση.'},
  announcement: {width:1280,height:720,detail:'Οριζόντια εικόνα με ευανάγνωστο κείμενο σε μικρή οθόνη.'},
  'fan-ad': {width:1080,height:1350,detail:'Κάθετη δημιουργική εικόνα για τη ροή. Επιτρέπονται και άλλες αναλογίες.'},
  'page-full': {width:1920,height:1080,detail:'Πλήρες πλάτος. Επιλέξτε το κατάλληλο ύψος για το περιεχόμενο.'},
  'page-half': {width:1200,height:675,detail:'Μισό πλάτος σε υπολογιστή, πλήρες πλάτος σε κινητό.'},
  'page-third': {width:960,height:540,detail:'Ένα τρίτο πλάτους σε υπολογιστή, πλήρες πλάτος σε κινητό.'}
} as const;
export type ImageRecommendation = keyof typeof imageRecommendations;
export function websiteImageRecommendation(width: unknown): ImageRecommendation {
  return width==='half'?'page-half':width==='third'?'page-third':'page-full';
}
function gcd(a:number,b:number):number { return b===0?a:gcd(b,a%b); }
export function recommendationLabel(kind: ImageRecommendation):string {
  const {width,height}=imageRecommendations[kind];
  const d=gcd(width,height);
  return `${width} × ${height} px (${width/d}:${height/d})`;
}
