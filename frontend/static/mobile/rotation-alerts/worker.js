// The per-match scope supplies only the signed-in route to open on a tap.
self.addEventListener('push',event=>{
  event.waitUntil(self.registration.showNotification('Λευτεριά FC',{
    body:'Ώρα για αλλαγή. Άνοιξε το χρονόμετρο του αγώνα.',
    tag:'lefteria-match-rotation',renotify:true,icon:'/mobile/club-logo.png',badge:'/mobile/club-logo.png'
  }));
});
self.addEventListener('notificationclick',event=>{
  event.notification.close();
  const match=/^\/mobile\/rotation-alerts\/([A-Za-z0-9_-]{1,128})\/$/.exec(new URL(self.registration.scope).pathname);
  event.waitUntil(self.clients.openWindow(match?'/app/match/'+match[1]+'#rotation-clock-title':'/app?tab=calendar'));
});
