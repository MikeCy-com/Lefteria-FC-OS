// Browser-side advisory selection checks. The domain upload API still validates
// decoded bytes, size, authority, ownership and record version.
const rasterTypes = ['image/jpeg','image/png','image/webp','image/gif'] as const;
export type ImageSelectionError = 'count'|'type'|'size';
export function validateImageSelection(
  files: ArrayLike<Pick<File,'type'|'size'>>, acceptedTypes: readonly string[], maxBytes: number
): ImageSelectionError|null {
  if(files.length!==1)return 'count';
  const file=files[0];
  if(!file||!rasterTypes.some(type=>type===file.type)||!acceptedTypes.includes(file.type))return 'type';
  if(!Number.isSafeInteger(file.size)||file.size<1||file.size>maxBytes)return 'size';
  return null;
}
