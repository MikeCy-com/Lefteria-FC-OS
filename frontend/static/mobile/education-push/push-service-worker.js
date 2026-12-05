/* Educational-only generic wake. Never inspect a push payload or store private data. */
self.addEventListener('push',event=>{
  event.waitUntil(self.registration.showNotification('Λευτεριά FC',{
    body:'Άνοιξε την εφαρμογή για την εκπαιδευτική σου ενημέρωση.',
    tag:'lefteria-education-wake',
    icon:'/mobile/club-logo.png',
    badge:'/mobile/club-logo.png',
    renotify:false
  }));
});
self.addEventListener('notificationclick',event=>{
  event.notification.close();
  event.waitUntil(self.clients.openWindow('/app?tab=traininghub'));
});
