import test from 'node:test';
import assert from 'node:assert/strict';
import {readComment,readReelPage,readReel,reelEmbedUrl,safeReelMedia,readReelLike} from '../src/lib/mobile/fan-reels.ts';

const id='acdafb30-4ce2-48fc-a8a6-bb16228d1411';
test('published official Reel media uses the club origin or exact provider addresses',()=>{
  for(const [provider,url] of [
    ['direct','https://media.lefteriafc.cy/uploads/reels/goals.mp4'],
    ['direct','https://lefteriafc.cy/club/plays.webm'],
    ['youtube','https://www.youtube.com/watch?v=abcdefghijk'],
    ['instagram','https://www.instagram.com/reel/official/'],
    ['tiktok','https://www.tiktok.com/@lf_club/video/12345'],
    ['facebook','https://www.facebook.com/reel/12345/']
  ])assert.ok(safeReelMedia(provider,url));
  for(const url of ['https://lefteriafc.cy.evil/media/game.mp4','http://lefteriafc.cy/media/game.mp4',
    'https://lefteriafc.cy/club/../private/file.mp4','https://media.lefteriafc.cy/other/video.mp4',
    'https://lefteriafc.cy/media/a.mp4?token=1','javascript:alert(1)'])assert.equal(safeReelMedia('direct',url),false);
  assert.equal(safeReelMedia('youtube','https://www.youtube.com/watch?v=abcdefghijk&x=1'),false);
});
test('the viewer accepts only scoped Reel data, active pagination, and acknowledged likes',()=>{
  const row={id,organization_id:'lefteria_fc',title:'Αγώνας',caption:'',liked:false,likes_count:3,comments_count:2,provider:'direct',
    published_at:'2026-12-08T09:00:00Z',media_url:'https://lefteriafc.cy/media/highlight.mp4'};
  assert.deepEqual(readReelPage({items:[{...row,private_extra:'unused'}],next_offset:20},0,readReel).items,[row]);
  assert.throws(()=>readReelPage({items:[row],next_offset:20},20,readReel));
  assert.throws(()=>readReel({...row,likes_count:-1}));
  assert.throws(()=>readReelLike({liked:false,likes_count:4},true));
});
test('the author can see their pending reply, and pending replies from another fan are rejected',()=>{
  const row={id,body:'Πάμε!',author_name:'Φίλαθλος',parent_id:null,own:true,state:'pending',created_at:'2026-12-08T09:00:00Z'};
  assert.deepEqual(readComment({...row,private_profile:'never'}),row);
  assert.throws(()=>readComment({...row,own:false}));
  assert.throws(()=>readComment({...row,parent_id:'different'}));
  assert.equal(readComment({...row,state:'approved',own:false}).state,'approved');
});

test('only canonical media may produce a player, on its official platform',()=>{
  const face='https://www.facebook.com/reel/12345/';
  assert.equal(reelEmbedUrl('youtube','https://www.youtube.com/watch?v=abcdefghijk'),'https://www.youtube.com/embed/abcdefghijk?autoplay=1&playsinline=1&rel=0');
  assert.equal(reelEmbedUrl('instagram','https://www.instagram.com/reel/official/'),'https://www.instagram.com/p/official/embed');
  assert.equal(reelEmbedUrl('tiktok','https://www.tiktok.com/@lf_club/video/12345'),'https://www.tiktok.com/embed/v2/12345');
  const player=new URL(reelEmbedUrl('facebook',face));
  assert.equal(player.origin+player.pathname,'https://www.facebook.com/plugins/video.php');
  assert.equal(player.searchParams.get('href'),face);
  assert.equal(reelEmbedUrl('facebook','https://www.facebook.com.evil/reel/12345/'),null);
  assert.equal(reelEmbedUrl('direct','https://media.lefteriafc.cy/media/goal.mp4'),null);
});
