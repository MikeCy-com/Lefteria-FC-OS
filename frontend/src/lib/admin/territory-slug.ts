// Friendly default for Greek and Latin names. Server uniqueness and validation
// remain authoritative; an administrator may override a collision.
const greek:Record<string,string>={α:'a',β:'v',γ:'g',δ:'d',ε:'e',ζ:'z',η:'i',θ:'th',ι:'i',κ:'k',λ:'l',μ:'m',ν:'n',ξ:'x',ο:'o',π:'p',ρ:'r',σ:'s',ς:'s',τ:'t',υ:'y',φ:'f',χ:'ch',ψ:'ps',ω:'o'};
export function territorySlug(name:string):string{
 return [...name.normalize('NFD').toLowerCase().replace(/\p{M}/gu,'')].map(c=>greek[c]??c).join('')
  .replace(/[^a-z0-9]+/g,'-').replace(/^-+|-+$/g,'').slice(0,120).replace(/-+$/g,'');
}
