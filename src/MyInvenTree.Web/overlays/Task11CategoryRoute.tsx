import { UserRoles } from '@lib/enums/Roles';
import { useParams } from 'react-router-dom';
import { useUserState } from '../../states/UserState';
import CategoryDetail from './CategoryDetail';
import P1MetadataPage from './P1MetadataPage';

export default function Task11CategoryRoute() {
  const user = useUserState();
  const { id } = useParams();
  if (user.hasViewRole(UserRoles.part_category) || (id && /^[1-9][0-9]*$/.test(id))) {
    return <CategoryDetail />;
  }
  return <P1MetadataPage />;
}
