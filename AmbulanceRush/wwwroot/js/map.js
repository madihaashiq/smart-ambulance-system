// Tracking map: shows hospitals and areas, then moves a simulated ambulance along the shortest route.
(function () {
  var map = L.map('map').setView([31.4950, 74.3200], 12);
  L.tileLayer('https://tile.openstreetmap.org/{z}/{x}/{y}.png', {
    maxZoom: 19, attribution: '&copy; OpenStreetMap contributors'
  }).addTo(map);

  var data = null, ambulance = null, routeLine = null, timer = null;
  var errBox = document.getElementById('mapError');
  var info = document.getElementById('routeInfo');
  var patientSel = document.getElementById('patientArea');
  var hospitalSel = document.getElementById('hospitalSelect');
  var startBtn = document.getElementById('startBtn');

  function showError(msg) { errBox.textContent = msg; errBox.classList.remove('d-none'); }
  function esc(t) { var d = document.createElement('div'); d.textContent = t; return d.innerHTML; }

  fetch('/Map/Data').then(function (r) {
    if (!r.ok) throw new Error('The database could not be reached. Run the SQL script first.');
    return r.json();
  }).then(function (d) {
    data = d;
    var byId = {};
    d.areas.forEach(function (a) { byId[a.areaId] = a; });

    // roads (grey lines)
    d.roads.forEach(function (rd) {
      var a = byId[rd.fromAreaId], b = byId[rd.toAreaId];
      if (!a || !b) return;
      L.polyline([[a.latitude, a.longitude], [b.latitude, b.longitude]], { color: '#9aa5b8', weight: 4, opacity: .7 })
        .bindTooltip(rd.travelMinutes + ' min').addTo(map);
    });
    // areas (blue dots)
    d.areas.forEach(function (a) {
      L.circleMarker([a.latitude, a.longitude], { radius: 7, color: '#1f4e79', fillColor: '#1f4e79', fillOpacity: .9 })
        .bindTooltip(a.areaName).addTo(map);
      patientSel.add(new Option(a.areaName, a.areaId));
    });
    // hospitals (red markers)
    d.hospitals.forEach(function (h) {
      L.marker([h.latitude, h.longitude]).bindPopup('<strong>' + esc(h.name) + '</strong><br>' +
        (h.hasAmbulance ? 'Has an ambulance' : 'No ambulance')).addTo(map);
      if (h.hasAmbulance) hospitalSel.add(new Option(h.name, h.hospitalId));
    });

    // opened right after a bed reservation: pick the same hospital and area, then start at once
    var q = new URLSearchParams(location.search);
    if (q.get('hospitalId') && q.get('areaId')) {
      hospitalSel.value = q.get('hospitalId');
      patientSel.value = q.get('areaId');
      setTimeout(function () { startBtn.click(); }, 400);
    }
  }).catch(function (e) { showError(e.message); startBtn.disabled = true; });

  startBtn.addEventListener('click', function () {
    if (!data) return;
    var h = data.hospitals.filter(function (x) { return x.hospitalId == hospitalSel.value; })[0];
    if (!h) return;
    clearInterval(timer);
    fetch('/Map/Route?fromAreaId=' + h.areaId + '&toAreaId=' + patientSel.value).then(function (r) {
      if (!r.ok) throw new Error('No road connects these two areas.');
      return r.json();
    }).then(function (route) { animate(h, route); })
      .catch(function (e) { info.className = 'alert alert-warning'; info.textContent = e.message; });
  });

  function animate(h, route) {
    var pts = route.points.map(function (p) { return [p.latitude, p.longitude]; });
    pts.unshift([h.latitude, h.longitude]);   // start at the hospital itself
    if (routeLine) map.removeLayer(routeLine);
    routeLine = L.polyline(pts, { color: '#c62828', weight: 5 }).addTo(map);
    map.fitBounds(routeLine.getBounds(), { padding: [40, 40] });

    var names = route.points.map(function (p) { return esc(p.name); }).join(' &rarr; ');
    info.className = 'alert alert-info';
    info.innerHTML = '<strong>Route:</strong> ' + names + ' &nbsp; <strong>Travel time:</strong> ' + route.totalMinutes + ' min (simulated)';

    if (!ambulance) {
      ambulance = L.marker(pts[0], { icon: L.divIcon({ className: '', html: '<div style="font-size:28px">🚑</div>', iconSize: [30, 30], iconAnchor: [15, 15] }) }).addTo(map);
    }
    ambulance.setLatLng(pts[0]);

    // 1 simulated minute = 0.5 real seconds, at 20 steps per second
    var totalSteps = Math.max(1, Math.round(route.totalMinutes * 10));
    var segs = pts.length - 1;
    var step = 0;
    timer = setInterval(function () {
      step++;
      var t = Math.min(1, step / totalSteps) * segs;
      var i = Math.min(segs - 1, Math.floor(t));
      var f = t - i;
      if (segs > 0) {
        ambulance.setLatLng([pts[i][0] + (pts[i + 1][0] - pts[i][0]) * f, pts[i][1] + (pts[i + 1][1] - pts[i][1]) * f]);
      }
      if (step >= totalSteps) {
        clearInterval(timer);
        var place = patientSel.options[patientSel.selectedIndex].text;
        info.className = 'alert alert-success';
        info.innerHTML = '✅ <strong>Your ambulance has reached ' + esc(place) + '.</strong> Travel time: ' + route.totalMinutes + ' min (simulated).';
        ambulance.bindPopup('🚑 Ambulance has arrived').openPopup();
      }
    }, 50);
  }
})();