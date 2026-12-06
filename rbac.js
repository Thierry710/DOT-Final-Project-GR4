/* ===== 4. ROLE RULES: menu links per role, and the batch steps each role may do ===== */
const MENU = {
  client:[["overview","Overview","⌂"],["orders","My orders","▤"],["place","Place an order","✎"]],
  producer:[["overview","Overview","⌂"],["batches","Orders and batches","❀"]],
  inspector:[["overview","Overview","⌂"],["queue","Sorting queue","✓"]],
  warehouse:[["overview","Overview","⌂"],["stages","Stage updates","⇄"]],
  admin:[["overview","Overview","⌂"],["orders","All orders","▤"],["users","Users","☺"]]
};
const allowed = (role, route) => !!MENU[role] && (MENU[role].some(m => m[0] === route) ||
  (route.startsWith("order-") && (role === "client" || role === "admin")));

// One entry per status a batch can be in: who moves it on, which endpoint, which form. From the OpenAPI spec.
// The server decides for real; this only drives the buttons. (The API also lets Admin export and deliver; the Admin menu has no batch page.)
const F = {
  method:{name:"method", label:"Processing method", type:"select", required:true, options:PROCESSING_METHODS.map(m => [m, m])},
  start:{name:"startDate", label:"Start date", type:"date", required:true},
  end:{name:"endDate", label:"End date (optional)", type:"date", required:false},
  weight:{name:"outputWeight", label:"Output weight (kg)", type:"number", min:"0.01", step:"any", required:true},
  moisture:{name:"moisturePercent", label:"Moisture (%)", type:"number", min:"0", max:"100", step:"0.1", required:true},
  facility:{name:"facility", label:"Facility", type:"text", required:true},
  result:{name:"result", label:"Result", type:"select", required:true, options:[["Passed","Pass"],["Failed","Fail"]]},
  grade:{name:"grade", label:"Grade (optional)", type:"text", required:false, max:"10"},
  remarks:{name:"remarks", label:"Remarks (optional, advised if it fails)", type:"text", required:false, max:"300"},
  location:{name:"locationName", label:"Storage location", type:"select", required:true, options:"locations"}
};
const NUMBERS = ["outputWeight", "moisturePercent"];
const STEPS = {
  Harvested:{role:"producer", action:"processing", label:"Record processing", to:"Processed", fields:[F.method, F.start, F.end, F.weight, F.moisture, F.facility]},
  Processed:{role:"producer", action:"transit", label:"Send in transit", to:"InTransit", fields:[]},    // server refuses if moisture is outside 9.0 to 12.5 %
  InTransit:{role:"warehouse", action:"receive", label:"Mark as received", to:"Received", fields:[]},
  Received:{role:"inspector", action:"sorting", label:"Start sorting", to:"Sorting", fields:[]},
  Sorting:{role:"inspector", action:"inspection", label:"Grade this batch", to:"Passed or Failed", fields:[F.result, F.grade, F.remarks]},
  Passed:{role:"warehouse", action:"pack", label:"Mark as packed", to:"Packed", fields:[]},
  Packed:{role:"warehouse", action:"store", label:"Store", to:"Stored", fields:[F.location]},
  Stored:{role:"warehouse", action:"export", label:"Mark as exported", to:"Exported", fields:[]},
  Exported:{role:"warehouse", action:"deliver", label:"Mark as delivered", to:"Delivered", fields:[]}
};
const stepFor = (role, stage) => (STEPS[stage] && STEPS[stage].role === role) ? STEPS[stage] : null;
const canMove = (role, stage) => !!stepFor(role, stage);
