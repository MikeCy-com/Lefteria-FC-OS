// Only these canonical concepts can leave the browser. Keep the keys in sync
// with AdminAssistantProvider. Preserve word order, tense and negation.
const concepts = {
	create: 'make creates making δημιουργια δημιουργησε δημιουργησω δημιουργησουμε δημιουργηστε φτιαξε φτιαξω φτιαξουμε φτιαξτε',
	add: 'insert include προσθεσε προσθεσω προσθεσουμε βαλε βαζω περασε καταχωρησε',
	arrange: 'set book plan organize organise schedule προγραμματισε προγραμματισουμε κλεισε κανονισε οργανωσε',
	new: 'νεο νεα νεοι νεοσ νεου καινουργιο καινουργια καινουριο καινουρια',
	draft: 'drafts προσχεδιο προσχεδια προχειρο προχειρα',
	cancel: 'cancellation cancellations cancelling canceling ακυρωση ακυρωσεισ ακυρωσε ακυρωστε ακυρωσω ακυρωσουμε ματαιωσε ματαιωση',
	cancelled: 'canceled ακυρωθηκε ακυρωθηκαν ακυρωμενεσ ακυρωμενα',
	call: 'καλεσε',
	off: 'out εκτοσ',
	skip: 'drop παραλειψε',
	postpone: 'reschedule move change αναβαλε αναβολη μεταθεσε αλλαξε μετακινησε',
	delete: 'remove erase διεγραψε διαγραφη σβησε αφαιρεσε',
	publish: 'send release δημοσιευσε στειλε',
	match: 'matches fixture fixtures αγωνασ αγωνα αγωνεσ αγωνων ματσ',
	game: 'games παιχνιδι παιχνιδια παιχνιδιου',
	friendly: 'friendlies φιλικο φιλικα φιλικου',
	kickoff: 'kick σεντρα',
	opponent: 'opponents αντιπαλοσ αντιπαλου αντιπαλον αντιπαλο αντιπαλοι',
	play: 'playing παιζουμε παιζει παιζουν παιξουμε παιξει',
	training: 'trainings workout workouts προπονηση προπονησεισ προπονησησ προπονησεων',
	practice: 'practices practise προπονουμαστε προπονουνται προπονουμε',
	session: 'sessions συνεδρια συνεδριεσ',
	drill: 'drills ασκηση ασκησεισ',
	today: 'todays tonight now σημερα σημερινη σημερινο σημερινεσ σημερινα σημερινοσ σημερινου τωρα αποψε',
	tomorrow: 'αυριο αυριανη αυριανο αυριανα αυριανεσ',
	next: 'upcoming nearest coming επομενη επομενο επομενοσ επομενου επομενεσ επομενα προσεχησ προσεχη προσεχεσ προσεχεισ',
	last: 'previous yesterday past περασμενοσ προηγουμενη προηγουμενο προηγουμενοσ χθεσ',
	week: 'weekly εβδομαδα εβδομαδασ βδομαδα',
	day: 'daily ημερα μερα',
	calendar: 'agenda programme program timetable ημερολογιο προγραμμα ατζεντα',
	event: 'events εκδηλωση εκδηλωσεισ',
	time: 'ωρα ωρεσ',
	place: 'location pitch field ground venue γηπεδο γηπεδου τοποθεσια',
	inbox: 'notifications notification alerts ειδοποιησεισ ειδοποιηση εισερχομενα εισερχομενων',
	pending: 'outstanding waiting open unresolved εκκρεμει εκκρεμουν εκκρεμοτητεσ εκκρεμοτητα αναμονη',
	attention: 'action needs απαιτει χρειαζεται προσοχη',
	orders: 'order purchases purchase παραγγελια παραγγελιεσ παραγγελιων παραγγελιασ',
	shop: 'store καταστημα καταστηματοσ',
	customer: 'customers πελατησ πελατων πελατεσ',
	messages: 'message mail email emails enquiries enquiry inquiries inquiry contacts contact μηνυμα μηνυματα μηνυματων αλληλογραφια επικοινωνια επικοινωνιασ',
	unread: 'αδιαβαστα αδιαβαστο αδιαβαστεσ',
	reply: 'replies responses respond unanswered απαντηση απαντησεισ απαντησω αναπαντητα',
	website: 'site form forms ιστοσελιδα ιστοσελιδασ ιστοτοπο ιστοτοπου φορμα φορμασ',
	teams: 'team squads squad ομαδα ομαδεσ ομαδασ ομαδων τμημα τμηματα',
	groups: 'group γκρουπ',
	academy: 'academies ακαδημια ακαδημιασ ακαδημιεσ',
	club: 'fc σωματειο σωματειου συλλογοσ συλλογο συλλογου λεφτερια λευτερια lefteria',
	history: 'founded foundation ιστορια ιδρυση ιδρυθηκε',
	information: 'facts info details πληροφοριεσ στοιχεια συγκεκριμενα',
	help: 'support guide instructions guidebook βοηθεια βοηθησε οδηγιεσ οδηγοσ',
	capabilities: 'options commands actions δυνατοτητεσ επιλογεσ εντολεσ ενεργειεσ',
	do: 'doing does κανω κανουμε κανεισ κανει',
	can: 'could able μπορω μπορεισ μπορει μπορουμε',
	please: 'θελω παρακαλω',
	show: 'display list see view check find tell δειξε εμφανισε βρεσ πεσ δω δουμε κοιτα ελεγξε ψαξε',
	happening: 'happens going γινεται γινονται τρεχει τρεχουν',
	scheduled: 'arranged booked προγραμματισμενο προγραμματισμενη προγραμματισμενεσ',
	have: 'has εχουμε εχω εχει εχουν',
	is: 'are ειναι ειμαστε',
	who: 'whom ποιοσ ποιον ποιοι',
	what: 'which τι ποια ποιο ποιεσ',
	how: 'πωσ',
	many: 'much ποσα ποσοι ποσεσ',
	when: 'ποτε',
	where: 'που',
	against: 'versus vs εναντιον κοντρα',
	with: 'με',
	without: 'χωρισ',
	for: 'για',
	about: 'regarding σχετικα περι',
	on: 'at στη στον στην στο στισ στα στου',
	up: '',
	and: 'also και επισησ',
	or: '',
	but: 'instead αλλα αντι',
	not: 'no never avoid μη μην οχι δεν δε'
};

const vocabulary = new Map<string, string>();
for (const [concept, variants] of Object.entries(concepts)) {
	vocabulary.set(concept, concept);
	if (variants) for (const word of variants.split(' ')) vocabulary.set(word, concept);
}

export function assistantTokens(prompt: string): string[] {
	if (prompt.length > 1000) return [];
	const words = prompt
		.toLowerCase()
		.normalize('NFD')
		.replace(/\p{M}+/gu, '')
		.replace(/ς/g, 'σ')
		.replace(/\b[a-z]+n['’]t\b/g, 'not')
		.split(/[\s,!?;·:()[\]«»"“”]+/u);
	const tokens: string[] = [];
	for (const word of words) {
		const token = vocabulary.get(word.replace(/\.+$/u, ''));
		if (token) tokens.push(token);
		// Avoid changing the meaning by truncating a late negation or second task.
		if (tokens.length > 24) return [];
	}
	return tokens;
}
