using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using LefteriaFc.Domain.Identity;
using LefteriaFc.Domain.Organizations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace LefteriaFc.Identity.IntegrationTests;

internal sealed partial class IdentityHttpChecks
{
    // Real HTTP/SQL checks: player and parent deliberately share the SAME
    // Academy room. Cross-organization fixtures alone cannot prove audience privacy.
    private async Task PlayerCommunicationHttpChecksAsync(AccountImportFixture fixture,
        HttpClient parent,HttpClient fcPlayer,HttpClient coach,HttpClient management,HttpClient fan)
    {
        var owner=fixture.Plan.Admins.Single().Id;
        var coachId=fixture.Plan.Mobiles.Single(m=>m.Role=="coach").Id;
        var parentId=fixture.Plan.Mobiles.Single(m=>m.Role=="parent").Id;
        var otherGroup=fixture.Prefix+"-communication-other";
        var records=new[]{fixture.ChildId,fixture.Prefix+"-communication-peer",fixture.Prefix+"-communication-other-player"};
        var phones=new[]{database.NewPhone(),database.NewPhone(),database.NewPhone()};
        var identities=new List<Guid>();
        var sessions=new List<Guid>();
        var messages=new List<Guid>();
        var conversations=new List<Guid>();
        var subscriptions=new[]{Guid.NewGuid(),Guid.NewGuid()};
        var noticeIds=new[]{"ann_"+Guid.NewGuid().ToString("N"),"ann_"+Guid.NewGuid().ToString("N"),"ann_"+Guid.NewGuid().ToString("N")};
        var audiences=new[]{"players","parents","both"};
        var mediaIds=new[]{Guid.NewGuid(),Guid.NewGuid(),Guid.NewGuid()};
        var pdf=Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\n%%EOF");
        var noticePath=AppAnnouncementPath(OrganizationIds.Academy,fixture.GroupId);
        var room=MessagePath(OrganizationIds.Academy,fixture.GroupId);
        const string archive="/api/mobile/app/announcements";
        const string inbox="/api/mobile/app/notifications";
        const string activity="/api/mobile/app/notifications/activity";
        const string summary="/api/mobile/app/notifications/unread-summary";
        using var tracked=factory.WithWebHostBuilder(host=>host.ConfigureAppConfiguration((_,config)=>
            config.AddInMemoryCollection(new Dictionary<string,string?>{["MobileAuth:TrainingSessionTrackingEnabled"]="true"})));
        var clients=Enumerable.Range(0,5).Select(_=>tracked.CreateClient(new(){AllowAutoRedirect=false})).ToArray();
        var player=clients[0];var peer=clients[1];var outsider=clients[2];var archiveParent=clients[3];var trackedCoach=clients[4];
        try
        {
            for(var i=0;i<3;i++)identities.Add(await database.SeedIdentityAsync(phones[i],MobileRole.Player,"Synthetic communication player"));
            await using(var db=database.CreateContext())
            {
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    INSERT INTO club.academy_groups(id,organization_id,name)
                      VALUES({otherGroup},{OrganizationIds.Academy},'Synthetic other communication group');
                    """);
                for(var i=1;i<3;i++)
                {
                    var group=i==1?fixture.GroupId:otherGroup;
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO club.players(id,organization_id,name,number,position,team_type,
                          primary_academy_group_id,is_active,is_archived,is_transferred,has_explicit_picker_fields)
                        VALUES({records[i]},{OrganizationIds.Academy},'Synthetic communication teammate',12,'Forward',
                          'Academy',{group},true,false,false,true);
                        """);
                }
                for(var i=0;i<3;i++)
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO identity.canonical_contact_bindings(collection,source_id,kind,normalized_phone,player_id,import_digest)
                          VALUES('players',{records[i]},'player_own',{phones[i].Digits},{records[i]},{fixture.Manifest.Digest});
                        INSERT INTO identity.mobile_record_links(identity_id,record_id,kind,role,normalized_phone,collection,is_primary)
                          VALUES({identities[i]},{records[i]},'player_own','player',{phones[i].Digits},'players',true);
                        """);
            }
            for(var i=0;i<clients.Length;i++)
            {
                var sequence=++clientSequence;database.TrackClient(sequence);
                clients[i].DefaultRequestHeaders.Add("X-Identity-Test-Client",sequence.ToString());
                var login=await LoginAsync(clients[i],i<3?phones[i]:i==3?fixture.ParentPhone:fixture.StaffPhone,
                    i<3?"player":i==3?"parent":"coach");
                sessions.Add(Guid.Parse(Claims(login.GetProperty("token").GetString()!).GetProperty("sid").GetString()!));
            }
            await SetManagementTestGrantsAsync(fixture,"super_admin",OrganizationIds.Academy);
            foreach(var member in new[]{parent,player,peer,coach,management})await GetAsync(member,room,200);
            await GetAsync(outsider,room,403);await GetAsync(fcPlayer,room,403);

            // Audience metadata and eligibility must survive every read path.
            await using(var db=database.CreateContext())
            {
                for(var i=0;i<3;i++)
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO club.admin_announcement_drafts(id,organization_id,group_id,title,body,status,version,created_by,audience)
                          VALUES({noticeIds[i]},{OrganizationIds.Academy},{fixture.GroupId},'Synthetic audience notice','Private test body','published',2,{owner},{audiences[i]});
                        INSERT INTO club.app_announcements(id,organization_id,group_id,title,body,published_by,audience)
                          VALUES({noticeIds[i]},{OrganizationIds.Academy},{fixture.GroupId},'Synthetic audience notice','Private test body',{owner},{audiences[i]});
                        INSERT INTO club.app_announcement_media(id,announcement_id,kind,file_name,content_type,content)
                          VALUES({mediaIds[i]},{noticeIds[i]},'attachment','audience.pdf','application/pdf',{pdf});
                        """);
            }
            foreach(var (client,allowed) in new[]{(player,new[]{0,2}),(peer,new[]{0,2}),(parent,new[]{1,2}),
                (coach,new[]{0,1,2}),(management,new[]{0,1,2})})
            {
                var notices=(await GetAsync(client,noticePath,200)).GetProperty("announcements");
                Check.True(notices.EnumerateArray().Select(n=>n.GetProperty("id").GetString()).ToHashSet()
                    .SetEquals(allowed.Select(i=>noticeIds[i])),"Same-group announcement audience leaked or omitted a notice.");
                foreach(var notice in notices.EnumerateArray())
                    Check.Equal(audiences[Array.IndexOf(noticeIds,notice.GetProperty("id").GetString())],
                        notice.GetProperty("audience").GetString(),"Published audience metadata changed.");
                var notifications=(await GetAsync(client,inbox,200)).GetProperty("notifications");
                Check.True(notifications.EnumerateArray().Select(n=>n.GetProperty("announcement_id").GetString()).ToHashSet()
                    .SetEquals(allowed.Select(i=>noticeIds[i])),"Notification inbox ignored the role audience.");
                Check.Equal(allowed.Length,(await GetAsync(client,summary,200)).GetProperty("announcements").GetProperty("unread_count").GetInt32(),
                    "Announcement unread count leaked an excluded audience.");
                var activities=(await GetAsync(client,activity+"?kind=announcement",200)).GetProperty("items");
                Check.True(activities.EnumerateArray().Select(n=>n.GetProperty("entity_id").GetString()).ToHashSet()
                    .SetEquals(allowed.Select(i=>noticeIds[i])),"Activity leaked an excluded announcement.");
                Check.True(activities.EnumerateArray().All(n=>n.GetProperty("channel").ValueKind==JsonValueKind.Null),
                    "Announcement activity acquired a message channel.");
            }
            foreach(var (client,allowed) in new[]{(player,new[]{0,2}),(archiveParent,new[]{1,2})})
            {
                Check.True((await GetAsync(client,archive,200)).GetProperty("announcements").EnumerateArray()
                    .Select(n=>n.GetProperty("id").GetString()).ToHashSet().SetEquals(allowed.Select(i=>noticeIds[i])),
                    "Tracked archive ignored audience eligibility.");
                for(var i=0;i<3;i++)
                {
                    var permitted=allowed.Contains(i);var detail=noticePath+"/"+noticeIds[i];
                    await GetAsync(client,noticePath+"?notice="+noticeIds[i],permitted?200:403);
                    await GetAsync(client,detail+"/media/"+mediaIds[i],permitted?200:403);
                }
            }
            await GetAsync(outsider,noticePath,403);await GetAsync(fan,noticePath,403);

            // No provider is called. Exercise the real durable enqueue and lease
            // recheck against fake endpoints, including an audience change at send time.
            await using(var db=database.CreateContext())
            {
                for(var i=0;i<2;i++)
                {
                    var identity=i==0?identities[0]:parentId;
                    await db.Database.ExecuteSqlInterpolatedAsync($"""
                        INSERT INTO club.mobile_push_subscriptions(id,identity_id,endpoint_hash,endpoint,p256dh,auth_secret,created_at,last_seen_at)
                          VALUES({subscriptions[i]},{identity},{new string(i==0?'c':'d',64)},
                            {"https://fcm.googleapis.com/fcm/send/synthetic-audience-"+subscriptions[i]},
                            {new string('A',87)},{new string('B',22)},clock_timestamp()-interval '1 hour',clock_timestamp());
                        """);
                }
                using var claim=JsonDocument.Parse(await db.Database.SqlQuery<string>($"""
                    SELECT club.claim_app_announcement_push_attempts({15})::text AS "Value"
                    """).SingleAsync());
                Check.Equal(4,claim.RootElement.GetProperty("deliveries").GetArrayLength(),"Push claim ignored audience restriction.");
                var forbidden=await db.Database.SqlQuery<int>($"""
                    SELECT count(*)::integer AS "Value" FROM club.app_announcement_push_attempts d
                    WHERE (d.announcement_id={noticeIds[0]} AND d.subscription_id={subscriptions[1]})
                       OR (d.announcement_id={noticeIds[1]} AND d.subscription_id={subscriptions[0]})
                    """).SingleAsync();
                Check.Equal(0,forbidden,"Push ledger queued an excluded recipient.");
                using var attempt=JsonDocument.Parse(await db.Database.SqlQuery<string>($"""
                    SELECT jsonb_build_object('id',id,'lease',lease_token)::text AS "Value"
                    FROM club.app_announcement_push_attempts WHERE announcement_id={noticeIds[0]} AND subscription_id={subscriptions[0]}
                    """).SingleAsync());
                var id=attempt.RootElement.GetProperty("id").GetGuid();var lease=attempt.RootElement.GetProperty("lease").GetGuid();
                Check.True(await db.Database.SqlQuery<bool>($"SELECT club.check_app_announcement_push_lease({id},{lease}) AS \"Value\"").SingleAsync(),
                    "Eligible player push lease was denied.");
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.app_announcements SET audience='parents' WHERE id={noticeIds[0]}");
                Check.True(!await db.Database.SqlQuery<bool>($"SELECT club.check_app_announcement_push_lease({id},{lease}) AS \"Value\"").SingleAsync(),
                    "Final push lease recheck ignored current audience.");
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.app_announcements SET audience='players' WHERE id={noticeIds[0]}");
            }
            for(var i=0;i<3;i++)
                foreach(var (client,permitted) in new[]{(player,i!=1),(parent,i!=0)})
                {
                    var detail=noticePath+"/"+noticeIds[i];
                    await PostAsync(client,detail+"/reactions",new{emoji="⚽",active=true},permitted?200:403);
                    await PostAsync(client,detail+"/seen",new{},permitted?200:403);
                }

            // Shared history stays separate. Channel supplied in a forged URL
            // cannot change the stored message scope, including mutation routes.
            foreach(var (suffix,channel) in new[]{("","shared"),("?channel=shared","shared"),("?channel=players","players")})
            {
                var emptyPage=await GetAsync(player,room+suffix,200);
                Check.Equal(0,emptyPage.GetProperty("messages").GetArrayLength(),"New channel unexpectedly had message history.");
                Check.Equal(channel,emptyPage.GetProperty("channel").GetString(),"Empty page did not confirm its channel.");
            }
            var shared=await PostAsync(parent,room,new{content="Shared family room"},200);
            messages.Add(shared.GetProperty("id").GetGuid());
            Check.Equal("shared",shared.GetProperty("channel").GetString(),"Legacy send did not use shared channel.");
            foreach(var member in new[]{player,peer,coach,management})
            {
                var sent=await PostAsync(member,room+"?channel=players",new{content="Players and authorized staff"},200);
                messages.Add(sent.GetProperty("id").GetGuid());
                Check.Equal("players",sent.GetProperty("channel").GetString(),"Player stream metadata was omitted.");
            }
            foreach(var member in new[]{player,peer,coach,management})
            {
                var playerPage=await GetAsync(member,room+"?channel=players",200);
                Check.Equal("players",playerPage.GetProperty("channel").GetString(),"Player page did not confirm its channel.");
                Check.Equal(4,playerPage.GetProperty("messages").GetArrayLength(),
                    "A current player/staff member missed the team player stream.");
                var sharedPage=await GetAsync(member,room,200);
                Check.Equal("shared",sharedPage.GetProperty("channel").GetString(),"Legacy page did not confirm the shared channel.");
                Check.Equal(1,sharedPage.GetProperty("messages").GetArrayLength(),
                    "Shared history mixed with player-channel text.");
            }
            foreach(var denied in new[]{parent,fan,outsider,fcPlayer})
            {
                await GetAsync(denied,room+"?channel=players",403);
                await PostAsync(denied,room+"?channel=players",new{content="Forbidden channel"},403);
            }
            await GetAsync(player,room+"?channel=invalid",422);
            await GetAsync(player,room+"?channel=players&channel=shared",422);
            var playerMessage=room+"/"+messages[1];
            await PutAsync(player,playerMessage,new{content="Wrong stream",version=1},403);
            await PrivateDeleteAsync(player,playerMessage+"?version=1",403);
            await PostAsync(peer,playerMessage+"/reactions",new{emoji="⚽",active=true},403);
            await PostAsync(peer,playerMessage+"/seen",new{version=1},403);
            await using(var db=database.CreateContext())
            {
                using var legacy=JsonDocument.Parse(await db.Database.SqlQuery<string>($"""
                    SELECT club.read_mobile_chat_messages({identities[0]},{phones[0].Digits},'player',
                      clock_timestamp()+interval '1 hour',{OrganizationIds.Academy},{fixture.GroupId},0)::text AS "Value"
                    """).SingleAsync());
                Check.Equal("shared",legacy.RootElement.GetProperty("channel").GetString(),
                    "Legacy SQL reader did not confirm the shared channel.");
                Check.Equal(1,legacy.RootElement.GetProperty("messages").GetArrayLength(),
                    "Legacy SQL reader mixed player-channel messages into shared history.");
            }
            await database.AssertRejectedSqlAsync("""
                SELECT club.mutate_mobile_chat_message(@actor,@phone,'player',clock_timestamp()+interval '1 hour',
                  'lefteria_fc_academy',@group,@message,1,'edit','Legacy scope bypass')
                """,PostgresErrorCodes.InsufficientPrivilege,new NpgsqlParameter("actor",identities[0]),
                  new NpgsqlParameter("phone",phones[0].Digits),new NpgsqlParameter("group",fixture.GroupId),
                  new NpgsqlParameter("message",messages[1]));
            await PutAsync(parent,playerMessage+"?channel=players",new{content="Forbidden edit",version=1},403);
            await PrivateDeleteAsync(parent,playerMessage+"?version=1&channel=players",403);
            await PostAsync(parent,playerMessage+"/reactions?channel=players",new{emoji="⚽",active=true},403);
            await PostAsync(parent,playerMessage+"/seen?channel=players",new{version=1},403);
            await GetAsync(parent,playerMessage+"/readers?channel=players",403);
            await PostAsync(peer,playerMessage+"/reactions?channel=players",new{emoji="⚽",active=true},200);
            await PostAsync(peer,playerMessage+"/seen?channel=players",new{version=1},200);
            await PutAsync(player,playerMessage+"?channel=players",new{content="Confirmed player edit",version=1},200);
            await PutAsync(player,playerMessage+"?channel=players",new{content="Stale player edit",version=1},409);
            var parentMessages=(await GetAsync(parent,activity+"?kind=group_message",200)).GetProperty("items");
            Check.Equal(0,parentMessages.GetArrayLength(),"Parent notification activity exposed the player stream.");
            Check.Equal(0,(await GetAsync(parent,"/api/mobile/chat/unread-summary",200)).GetProperty("unread_count").GetInt32(),
                "Player-channel messages leaked through the parent's unread count.");
            Check.True((await GetAsync(player,activity+"?kind=group_message",200)).GetProperty("items").EnumerateArray()
                .Any(n=>n.GetProperty("channel").GetString()=="players"),"Activity lost the player's channel destination.");

            // Private discovery is staff-only for players; canonical roster IDs
            // never substitute for the guarded mobile identity recipient UUID.
            var contactsUrl=PrivateBase+"/contacts?organization="+OrganizationIds.Academy+"&group="+fixture.GroupId;
            var contacts=(await GetAsync(coach,contactsUrl,200)).GetProperty("contacts");
            Check.True(contacts.EnumerateArray().Any(n=>n.GetProperty("id").GetGuid()==identities[0]&&n.GetProperty("role").GetString()=="player"),
                "Assigned coach cannot discover the linked player recipient.");
            Check.True(!contacts.EnumerateArray().Any(n=>n.GetProperty("id").GetGuid()==identities[2]),"Staff discovered another group's player.");
            Check.True(!(await GetAsync(parent,contactsUrl,200)).GetProperty("contacts").EnumerateArray()
                .Any(n=>n.GetProperty("role").GetString()=="player"),"Parent discovered private player contacts.");
            await GetAsync(player,contactsUrl,403);
            foreach(var (caller,recipient,group) in new[]{(player,coachId,fixture.GroupId),(player,identities[1],fixture.GroupId),
                (parent,identities[0],fixture.GroupId),(coach,identities[2],otherGroup)})
                await PostAsync(caller,PrivateBase+"/invitations",new{organization_id=OrganizationIds.Academy,group_id=group,recipient_id=recipient},403);
            var invitation=await PostAsync(coach,PrivateBase+"/invitations",new{organization_id=OrganizationIds.Academy,group_id=fixture.GroupId,recipient_id=identities[0]},200);
            var conversation=invitation.GetProperty("id").GetGuid();conversations.Add(conversation);var thread=PrivateThread(conversation);
            Check.Equal("player",invitation.GetProperty("partner_role").GetString(),"Staff invitation lost recipient role.");
            Check.True((await GetAsync(player,PrivateBase+"/conversations",200)).GetProperty("conversations").EnumerateArray()
                .Any(n=>n.GetProperty("id").GetGuid()==conversation&&!n.GetProperty("is_initiator").GetBoolean()),"Player did not receive staff invitation.");
            await PostAsync(coach,thread+"/messages",new{content="Before consent"},403);
            await PostAsync(player,thread+"/messages",new{content="Before consent"},403);
            await PostAsync(player,thread+"/respond",new{accept=true},200);
            var staffMessage=await PostAsync(coach,thread+"/messages",new{content="Private training feedback"},200);
            var privateId=staffMessage.GetProperty("id").GetGuid();
            await PostAsync(player,thread+"/messages",new{content="Player reply"},200);
            foreach(var denied in new[]{parent,peer,outsider,fcPlayer,management,fan})await GetAsync(denied,thread+"/messages",403);
            Check.Equal(1,(await GetAsync(player,PrivateBase+"/unread-summary",200)).GetProperty("unread_count").GetInt32(),
                "Player staff unread message was not counted.");
            Check.Equal(1,(await GetAsync(player,summary,200)).GetProperty("private_messages").GetProperty("unread_count").GetInt32(),
                "Combined player notification summary omitted the private conversation.");
            Check.True((await GetAsync(player,activity+"?kind=private_message",200)).GetProperty("items").EnumerateArray()
                .Any(n=>n.GetProperty("conversation_id").GetGuid()==conversation&&n.GetProperty("channel").ValueKind==JsonValueKind.Null),
                "Player private activity omitted the scoped conversation.");
            await PostAsync(player,thread+"/messages/"+privateId+"/seen",new{version=1},200);
            Check.Equal(0,(await GetAsync(player,PrivateBase+"/unread-summary",200)).GetProperty("unread_count").GetInt32(),"Player read receipt did not clear unread state.");
            var managerInvite=await PostAsync(management,PrivateBase+"/invitations",new{organization_id=OrganizationIds.Academy,group_id=fixture.GroupId,recipient_id=identities[0]},200);
            var managerConversation=managerInvite.GetProperty("id").GetGuid();conversations.Add(managerConversation);
            await PostAsync(player,PrivateThread(managerConversation)+"/respond",new{accept=false},200);
            await PostAsync(management,PrivateThread(managerConversation)+"/messages",new{content="Declined bypass"},403);

            await using(var db=database.CreateContext())
            {
                await db.RosterPlayers.Where(p=>p.Id==fixture.ChildId).ExecuteUpdateAsync(s=>s.SetProperty(p=>p.IsTransferred,true));
                try
                {
                    await GetAsync(player,room+"?channel=players",403);
                    await GetAsync(player,noticePath,403);
                    await GetAsync(player,thread+"/messages",403);
                    await PostAsync(coach,thread+"/messages",new{content="Revoked player"},403);
                }
                finally{await db.RosterPlayers.Where(p=>p.Id==fixture.ChildId).ExecuteUpdateAsync(s=>s.SetProperty(p=>p.IsTransferred,false));}
                await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.staff SET is_archived=true WHERE id={fixture.StaffId}");
                try
                {
                    await GetAsync(coach,room+"?channel=players",403);
                    await GetAsync(player,thread+"/messages",403);
                }
                finally{await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE club.staff SET is_archived=false WHERE id={fixture.StaffId}");}
            }
            await PrivateDeleteAsync(player,playerMessage+"?version=2&channel=players",200);
            await PrivateDeleteAsync(player,thread+"/for-me",200);
            Check.Equal(0,(await GetAsync(player,thread+"/messages",200)).GetProperty("messages").GetArrayLength(),
                "Player hide-for-me resurfaced older conversation history.");

            // Retaining a signed bearer is not session authority. Use the real
            // role-switch and logout endpoints so generation rotation and revocation
            // deny both reads and mutations even while the JWT itself has not expired.
            var lifecycleStaff=await PostAsync(coach,thread+"/messages",new{content="Session authority receipt check"},200);
            var lifecycleStaffId=lifecycleStaff.GetProperty("id").GetGuid();
            var lifecycleReply=await PostAsync(player,thread+"/messages",new{content="Current player session reply"},200);
            var lifecycleReplyPath=thread+"/messages/"+lifecycleReply.GetProperty("id").GetGuid();
            var playerHistoryCount=(await GetAsync(player,thread+"/messages",200)).GetProperty("messages").GetArrayLength();
            var playerGroupCount=(await GetAsync(player,room+"?channel=players",200)).GetProperty("messages").GetArrayLength();
            Check.Equal(1,(await GetAsync(player,PrivateBase+"/unread-summary",200)).GetProperty("unread_count").GetInt32(),
                "Session revocation fixture needs a currently readable unseen staff message.");

            async Task AssertRetainedPlayerCommunicationDeniedAsync()
            {
                foreach(var path in new[]{PrivateBase+"/conversations",thread+"/messages",PrivateBase+"/unread-summary",
                    room+"?channel=players",room+"?channel=shared","/api/mobile/chat/unread-summary",inbox,summary,
                    activity+"?kind=private_message",activity+"?kind=group_message",activity+"?kind=announcement"})
                    Check.Equal("not_authenticated",(await GetAsync(player,path,401)).GetProperty("code").GetString(),
                        "Retained player bearer was not rejected as a revoked session.");
                await PostAsync(player,thread+"/messages",new{content="Retained session private write"},401);
                await PutAsync(player,lifecycleReplyPath,new{content="Retained session private edit",version=1},401);
                await PrivateDeleteAsync(player,lifecycleReplyPath+"?version=1",401);
                await PrivateDeleteAsync(player,thread+"/for-me",401);
                await PostAsync(player,thread+"/messages/"+lifecycleStaffId+"/seen",new{version=1},401);
                await PostAsync(player,room+"?channel=players",new{content="Retained session player-channel write"},401);
                await PostAsync(player,room+"/"+messages[2]+"/seen?channel=players",new{version=1},401);
                await PostAsync(player,room+"/"+messages[2]+"/reactions?channel=players",new{emoji="⚽",active=true},401);
            }

            var retainedToken=player.DefaultRequestHeaders.Authorization!.Parameter!;
            var retainedClaims=Claims(retainedToken);
            var generation=long.Parse(retainedClaims.GetProperty("training_generation").ToString(),
                System.Globalization.CultureInfo.InvariantCulture);
            var fanToken=(await PostAsync(player,"/api/mobile/auth/switch-role",new{role="fan"},200))
                .GetProperty("token").GetString()!;
            Check.Equal((generation+1).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Claims(fanToken).GetProperty("training_generation").ToString(),"Role switch did not rotate the player generation.");
            Check.Equal(retainedClaims.GetProperty("sid").GetString(),Claims(fanToken).GetProperty("sid").GetString(),
                "Role switch unexpectedly changed device session identity.");
            // PostAsync leaves the old bearer in the client. It must now fail.
            await GetAsync(player,thread+"/messages",401);
            player.DefaultRequestHeaders.Authorization=new("Bearer",fanToken);
            var currentToken=(await PostAsync(player,"/api/mobile/auth/switch-role",new{role="player"},200))
                .GetProperty("token").GetString()!;
            Check.Equal((generation+2).ToString(System.Globalization.CultureInfo.InvariantCulture),
                Claims(currentToken).GetProperty("training_generation").ToString(),"Returning to player did not rotate the generation again.");
            Check.Equal(retainedClaims.GetProperty("sid").GetString(),Claims(currentToken).GetProperty("sid").GetString(),
                "Returning to player unexpectedly changed device session identity.");
            // Same device and player identity are current again, but the retained
            // generation is still stale. Identity-only checks must not admit it.
            player.DefaultRequestHeaders.Authorization=new("Bearer",retainedToken);
            await AssertRetainedPlayerCommunicationDeniedAsync();
            player.DefaultRequestHeaders.Authorization=new("Bearer",currentToken);
            Check.Equal(playerHistoryCount,(await GetAsync(player,thread+"/messages",200)).GetProperty("messages").GetArrayLength(),
                "Rejected retained-token private operations changed visible history.");
            Check.Equal(playerGroupCount,(await GetAsync(player,room+"?channel=players",200)).GetProperty("messages").GetArrayLength(),
                "Rejected retained-token channel write changed history.");
            Check.Equal(1,(await GetAsync(player,PrivateBase+"/unread-summary",200)).GetProperty("unread_count").GetInt32(),
                "Rejected retained-token receipt changed the unread count.");
            await PostAsync(player,thread+"/messages",new{content="Fresh rotated player reply"},200);
            var freshChannel=await PostAsync(player,room+"?channel=players",new{content="Fresh rotated player message"},200);
            messages.Add(freshChannel.GetProperty("id").GetGuid());
            var loggedOut=await PostAsync(player,"/api/mobile/auth/training-session/logout",new{},200);
            Check.True(loggedOut.GetProperty("revoked").GetBoolean(),"Tracked player logout was not confirmed.");
            await AssertRetainedPlayerCommunicationDeniedAsync();
            await using(var db=database.CreateContext())
                Check.Equal(0,await db.Database.SqlQuery<int>($"""
                    SELECT count(*)::integer AS "Value" FROM club.app_private_read_receipts
                    WHERE message_id={lifecycleStaffId} AND reader_identity_id={identities[0]}
                    """).SingleAsync(),"Rotated or logged-out player bearer persisted a private receipt.");

            // Staff communications also honor an explicitly tracked session.
            // Logging out one tracked device does not retire the existing legacy
            // coach session or change the accepted conversation's participants.
            await GetAsync(trackedCoach,thread+"/messages",200);
            await GetAsync(trackedCoach,room+"?channel=players",200);
            var trackedCoachReply=await PostAsync(trackedCoach,thread+"/messages",new{content="Current tracked coach reply"},200);
            var trackedCoachReplyPath=thread+"/messages/"+trackedCoachReply.GetProperty("id").GetGuid();
            var trackedCoachGroup=await PostAsync(trackedCoach,room+"?channel=players",new{content="Current tracked coach channel message"},200);
            messages.Add(trackedCoachGroup.GetProperty("id").GetGuid());
            var coachLogout=await PostAsync(trackedCoach,"/api/mobile/auth/training-session/logout",new{},200);
            Check.True(coachLogout.GetProperty("revoked").GetBoolean(),"Tracked coach logout was not confirmed.");
            foreach(var path in new[]{thread+"/messages",PrivateBase+"/conversations",PrivateBase+"/unread-summary",
                room+"?channel=players","/api/mobile/chat/unread-summary",inbox,summary,
                activity+"?kind=private_message",activity+"?kind=group_message"})
                Check.Equal("not_authenticated",(await GetAsync(trackedCoach,path,401)).GetProperty("code").GetString(),
                    "Logged-out tracked coach bearer retained communication access.");
            await PostAsync(trackedCoach,thread+"/messages",new{content="Logged-out coach private write"},401);
            await PutAsync(trackedCoach,trackedCoachReplyPath,new{content="Logged-out coach edit",version=1},401);
            await PrivateDeleteAsync(trackedCoach,trackedCoachReplyPath+"?version=1",401);
            await PostAsync(trackedCoach,lifecycleReplyPath+"/seen",new{version=1},401);
            await PostAsync(trackedCoach,room+"?channel=players",new{content="Logged-out coach channel write"},401);
            await GetAsync(coach,thread+"/messages",200);
            await GetAsync(coach,room+"?channel=players",200);
        }
        finally
        {
            foreach(var client in clients)client.Dispose();
            await SetManagementTestGrantsAsync(fixture,"super_admin",OrganizationIds.Club);
            await using var db=database.CreateContext();
            foreach(var id in conversations)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM club.app_private_conversation_views WHERE conversation_id={id};
                    DELETE FROM club.app_private_read_receipts WHERE message_id IN(SELECT id FROM club.app_private_messages WHERE conversation_id={id});
                    DELETE FROM club.app_private_message_revisions WHERE message_id IN(SELECT id FROM club.app_private_messages WHERE conversation_id={id});
                    DELETE FROM club.app_private_messages WHERE conversation_id={id};
                    DELETE FROM club.app_private_conversations WHERE id={id};
                    """);
            foreach(var id in messages)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM club.app_chat_read_receipts WHERE message_id={id};
                    DELETE FROM club.app_chat_reactions WHERE message_id={id};
                    DELETE FROM club.app_chat_message_revisions WHERE message_id={id};
                    DELETE FROM club.app_chat_messages WHERE id={id};
                    """);
            foreach(var id in noticeIds)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM club.app_announcement_read_receipts WHERE announcement_id={id};
                    DELETE FROM club.app_announcement_reactions WHERE announcement_id={id};
                    DELETE FROM club.app_announcement_push_attempts WHERE announcement_id={id};
                    DELETE FROM club.app_announcement_notification_events WHERE announcement_id={id};
                    DELETE FROM club.app_announcement_media WHERE announcement_id={id};
                    DELETE FROM club.app_announcements WHERE id={id};
                    DELETE FROM club.admin_announcement_drafts WHERE id={id};
                    """);
            foreach(var id in subscriptions)await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM club.mobile_push_subscriptions WHERE id={id}");
            foreach(var id in sessions)await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM identity.training_mobile_sessions WHERE device_session_id={id}");
            for(var i=0;i<identities.Count;i++)
                await db.Database.ExecuteSqlInterpolatedAsync($"""
                    DELETE FROM identity.mobile_record_links WHERE identity_id={identities[i]};
                    DELETE FROM identity.canonical_contact_bindings WHERE collection='players' AND kind='player_own'
                      AND source_id={records[i]} AND normalized_phone={phones[i].Digits};
                    """);
            for(var i=1;i<3;i++)await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM club.players WHERE id={records[i]}");
            await db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM club.academy_groups WHERE id={otherGroup}");
            // These phones belong only to this nested fixture. A successful OTP
            // also creates a neutral Fan identity, even when Player is selected.
            // NewPhone's outer-suite cleanup runs too late for account-import
            // reconciliation, so remove both roles and any partially tracked login.
            var ownedPhones=phones.Select(phone=>phone.Digits).ToArray();
            await db.OtpChallenges.Where(row=>ownedPhones.Contains(row.NormalizedPhone)).ExecuteDeleteAsync();
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                DELETE FROM identity.training_mobile_sessions s
                USING identity.mobile_identities i
                WHERE s.identity_id=i.id AND i.normalized_phone=ANY({ownedPhones})
                """);
            await db.MobileIdentities.Where(row=>ownedPhones.Contains(row.NormalizedPhone)).ExecuteDeleteAsync();
        }
    }
}
