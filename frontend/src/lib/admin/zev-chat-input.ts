export const commandInputLimit=500;
export const privateInputLimit=2000;
export const inputMode=(text:string):'command'|'read-only'|'too-long'=>
  text.length>privateInputLimit?'too-long':text.length>commandInputLimit?'read-only':'command';

/** Include a small previous chat only for short follow-ups. Never abbreviate
 * the current question, and never inherit tool observations or authority. */
export function privatePrompt(question:string,last?:{chat?:boolean;question:string;answer:{text:string}}):string{
  if(inputMode(question)==='too-long')throw Error('Private input limit');
  const prior=last?.chat&&question.length<=180?
    'Previous: '+last.question.slice(0,100)+' / '+last.answer.text.slice(0,160)+'\nNow: ':'';
  return prior+question;
}
