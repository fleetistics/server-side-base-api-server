Step #1

Review this handoff from design to import it into already existed .net core + EF + Postgress API server and React portal. 

the exact details of implementation will be discussed later

the first step shoudld be areas/hierarchy recognizion, needed internal services to handle logic outside the UI - like notifications, expirations, integration, mixed area

1. Skip 
- site menu, header and bar with "Viewing as" sections - it is already migrated
- Ask Bart floating button and popup opened by it
- Admin/Security
- Admin/UserManagement
- Portal Admin/Roles
- Portal Admin/Developer

2. all logic/pages/structures is grouped by areas recognized from  design menu structure, design creator comments/request, logic of grouping/interconnected pages
3. to handle logic/structures/pages shared by several areas should be create mixed area






Step #2

d:\work\clients\Fleetistics\new-gen\client-side-base-portal\
d:\work\clients\Fleetistics\new-gen\server-side-base-api-server\
use attached files and referenced projects

review the current design handoff

assuming that:
auth/login/user/roles/usergroups/invitation management are handled 

company, account from design are company in server-side-base-api-server
user, contacts from design are users in server-side-base-api-server
skip Admin/Security, Admin/UserManagement, Portal Admin/Roles, Portal Admin/Developer

gps assests from design are gpsDevice in  server-side-base-api-server
latest position on map is in GpsDeviceMapState, device parameters are in GpsDeviceStateData.Data as json with structure DeviceStateData
update device position and parameters, sync the list of devices with external providers are handled by the other service, skip it

