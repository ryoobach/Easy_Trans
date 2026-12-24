const target = document.getElementById("target");
const status = document.getElementById("status");
chrome.storage.local.get(["defaultTarget"]).then(value => {
  target.value = value.defaultTarget || "lo";
  status.textContent = "현재 설정: " + target.options[target.selectedIndex].text;
});
document.getElementById("save").addEventListener("click", async () => {
  await chrome.storage.local.set({ defaultTarget: target.value, settingsSchemaVersion: 2 });
  status.textContent = "저장했습니다.";
});
