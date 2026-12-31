import {publicApi} from './public-content';
import {BOARD_OWNER,BOARD_SLUG} from '../playerx/board-settings';
import {activeBoards,boardResponse} from './stadium-boards';

export function playerXSigns(){
  return boardResponse(async()=>{
    // Use fixed public reads. The school request and its headers never enter the API client.
    const api=publicApi(2500);
    const [cms,feed]=await Promise.all([
      api.GET('/api/public/website/pages',{params:{query:{organization_id:BOARD_OWNER,slug:BOARD_SLUG}},
        redirect:'error',parseAs:'text'}),
      api.GET('/api/public/sections',{params:{query:{organization_id:BOARD_OWNER,projection:'home'}},redirect:'error'})
    ]);
    if(!cms.response.ok||!feed.response.ok||typeof cms.data!=='string'||!feed.data)throw Error('No publication');
    return activeBoards(JSON.parse(cms.data),feed.data);
  });
}
