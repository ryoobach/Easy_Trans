const target = document.getElementById("target");
const sendMode = document.getElementById("sendMode");
const status = document.getElementById("status");

chrome.storage.local.get(["defaultTarget", "sendMode"]).then(value => {
  target.value = value.defaultTarget || "lo";
  sendMode.value = value.sendMode || "translated";
  status.textContent = "현재 설정을 불러왔습니다.";
});

document.getElementById("save").addEventListener("click", async () => {
  await chrome.storage.local.set({
    defaultTarget: target.value,
    sendMode: sendMode.value,
    settingsSchemaVersion: 3
  });
  status.textContent = "저장했습니다.";
});