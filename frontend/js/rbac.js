/* ===== 4. ROLE RULES: menu links per role, and the batch steps each role may do ===== */
// [route, label, icon]. The server is the real check; this only decides what to show.
const MENU = {
  client:[["overview","Overview","home"],["orders","My orders","orders"],["place","Place an order","plus"],["track","Track a batch","qr"],["security","Security","lock"]],
  producer:[["overview","Overview","home"],["orders","Open orders","orders"],["batches","My batches","bean"],["track","Track a batch","qr"],["security","Security","lock"]],
  inspector:[["overview","Overview","home"],["queue","Sorting queue","check"],["batches","All batches","bean"],["track","Track a batch","qr"],["security","Security","lock"]],
  warehouse:[["overview","Overview","home"],["stages","Stage updates","truck"],["batches","All batches","bean"],["track","Track a batch","qr"],["security","Security","lock"]],
  admin:[["overview","Overview","home"],["orders","All orders","orders"],["batches","All batches","bean"],["users","Users","users"],["audit","Audit log","shield"],["track","Track a batch","qr"],["security","Security","lock"]]
};
const STAFF = ["admin","producer","inspector","warehouse"];
const allowed = (role, route) => !!MENU[role] && (MENU[role].some(m => m[0] === route) ||
  (route.startsWith("order-") && (role === "client" || role === "admin")) ||
  (route.startsWith("batch-") && STAFF.includes(role)) ||
  route.startsWith("trace-"));

// One entry per status a batch can be in: who moves it on, which endpoint, which form. From the OpenAPI spec.
// `roles` lists every role the API accepts for that endpoint (transit: Producer or Warehouse; export and deliver: Warehouse or Admin).
const F = {
  method:{name:"method", label:"Processing method", type:"select", required:true, options:PROCESSING_METHODS.map(m => [m, m])},
  start:{name:"startDate", label:"Start date", type:"date", required:true},
  end:{name:"endDate", label:"End date (optional)", type:"date", required:false},
  weight:{name:"outputWeight", label:"Output weight (kg)", type:"number", min:"0.01", step:"any", required:true},
  moisture:{name:"moisturePercent", label:"Moisture (%)", type:"number", min:"0", max:"100", step:"0.1", required:true, hint:"Must be 9.0 to 12.5 % to leave for transit."},
  facility:{name:"facility", label:"Facility", type:"text", required:true, max:"150"},
  result:{name:"result", label:"Result", type:"select", required:true, options:[["Passed","Pass"],["Failed","Fail"]]},
  grade:{name:"grade", label:"Grade (optional)", type:"text", required:false, max:"10"},
  remarks:{name:"remarks", label:"Remarks (required if it fails)", type:"text", required:false, max:"300"},
  location:{name:"locationName", label:"Storage location", type:"select", required:true, options:"locations"}
};
const NUMBERS = ["outputWeight", "moisturePercent"];
const STEPS = {
  Harvested:{roles:["producer"], action:"processing", label:"Record processing", to:"Processed", icon:"flask", fields:[F.method, F.start, F.end, F.weight, F.moisture, F.facility]},
  Processed:{roles:["producer", "warehouse"], action:"transit", label:"Send in transit", to:"InTransit", icon:"truck", fields:[]},    // server refuses if moisture is outside 9.0 to 12.5 %
  InTransit:{roles:["warehouse"], action:"receive", label:"Mark as received", to:"Received", icon:"box", fields:[]},
  Received:{roles:["inspector"], action:"sorting", label:"Start sorting", to:"Sorting", icon:"check", fields:[]},
  Sorting:{roles:["inspector"], action:"inspection", label:"Grade this batch", to:"Passed or Failed", icon:"scale", fields:[F.result, F.grade, F.remarks]},
  Passed:{roles:["warehouse"], action:"pack", label:"Mark as packed", to:"Packed", icon:"box", fields:[]},
  Packed:{roles:["warehouse"], action:"store", label:"Store", to:"Stored", icon:"pin", fields:[F.location]},
  Stored:{roles:["warehouse", "admin"], action:"export", label:"Mark as exported", to:"Exported", icon:"truck", fields:[]},
  Exported:{roles:["warehouse", "admin"], action:"deliver", label:"Mark as delivered", to:"Delivered", icon:"check", fields:[]}
};
const stepFor = (role, stage) => (STEPS[stage] && STEPS[stage].roles.includes(role)) ? STEPS[stage] : null;
const canMove = (role, stage) => !!stepFor(role, stage);
// "Producer or Warehouse" for the screen: who can do the next step of a batch in this stage.
const whoMoves = stage => STEPS[stage] ? STEPS[stage].roles.map(roleName).join(" or ") : "";
