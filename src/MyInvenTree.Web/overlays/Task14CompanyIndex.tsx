import { Alert, Stack, Title } from '@mantine/core';
import { ModelType } from '@lib/enums/ModelType';
import { useUserState } from '../../states/UserState';
import { CompanyTable } from '../../tables/company/CompanyTable';

export default function Task14CompanyIndex() {
  const user = useUserState();
  if (!user.hasViewPermission(ModelType.company)) {
    return <Alert color='orange'>Company catalog is not available to this account.</Alert>;
  }
  return <Stack data-testid='task14-company-index'>
    <Title order={2}>Companies</Title>
    <CompanyTable companyType='all' path='company' />
  </Stack>;
}
